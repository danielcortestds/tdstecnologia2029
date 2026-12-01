using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TdsTecnologia2027.Web.Data;
using TdsTecnologia2027.Web.Models;

namespace TdsTecnologia2027.Web.Services;

/// <summary>
/// Envia a compra APROVADA direto do servidor para o Meta (Conversions API) e o
/// GA4 (Measurement Protocol), além do envio do navegador (GTM). Assim, quem fecha
/// a aba depois de pagar também é contado. A desduplicação é feita pelo
/// <c>event_id = "purchase_" + Id do pedido</c> (Meta) e pelo <c>transaction_id</c>
/// (GA4), que são os mesmos usados na página de retorno. Nunca lança: uma falha
/// aqui não pode travar a liberação do acesso.
/// </summary>
public class ConversaoServerService
{
    private const int MaxTentativas = 3;
    private const string GraphVersao = "v21.0";

    private readonly ApplicationDbContext _db;
    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<ConversaoServerService> _logger;

    public ConversaoServerService(IHttpClientFactory httpFactory, ApplicationDbContext db,
        ILogger<ConversaoServerService> logger)
    {
        _httpFactory = httpFactory;
        _db = db;
        _logger = logger;
    }

    /// <summary>
    /// Tenta enviar a compra ao Meta e ao GA4 (cada canal só uma vez, marcado por
    /// timestamp no pedido). Idempotente, com no máximo <see cref="MaxTentativas"/>
    /// tentativas. Nunca lança.
    /// </summary>
    public async Task TentarEnviarAsync(Pedido pedido)
    {
        try
        {
            if (pedido.Status != StatusPedido.Pago) return;
            if (pedido.MetaCapiEnviadoEm != null && pedido.Ga4MpEnviadoEm != null) return;
            if (pedido.EnvioServerTentativas >= MaxTentativas) return;

            var cfg = await _db.ConfiguracoesLoja.AsNoTracking().FirstOrDefaultAsync();
            if (cfg == null || !cfg.RastreamentoServidorAtivo) return;
            if (!cfg.MetaConfigurado && !cfg.Ga4Configurado) return;

            pedido.EnvioServerTentativas++;

            var (slug, nome) = await ResolverCursoAsync(pedido);
            var valor = ValorPago(pedido);

            if (pedido.MetaCapiEnviadoEm == null && cfg.MetaConfigurado)
            {
                var (ok, _) = await EnviarMetaAsync(cfg, pedido, slug, nome, valor, cfg.MetaTestEventCode);
                if (ok) pedido.MetaCapiEnviadoEm = DateTime.Now;
            }
            if (pedido.Ga4MpEnviadoEm == null && cfg.Ga4Configurado)
            {
                var (ok, _) = await EnviarGa4Async(cfg, pedido, slug, nome, valor, debug: false);
                if (ok) pedido.Ga4MpEnviadoEm = DateTime.Now;
            }

            await _db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[TDS] Falha ao enviar conversão (servidor) do pedido {Id}.", pedido.Id);
        }
    }

    /// <summary>
    /// Envio de teste para o admin: usa o último pedido pago (ou um exemplo) e envia
    /// ao Meta com o test_event_code e ao GA4 no endpoint de depuração. Devolve as
    /// respostas cruas, sem marcar nada no pedido. Não conta em produção.
    /// </summary>
    public async Task<(string meta, string ga4)> TestarAsync()
    {
        var cfg = await _db.ConfiguracoesLoja.AsNoTracking().FirstOrDefaultAsync();
        if (cfg == null) return ("Configuração da loja não encontrada.", "Configuração da loja não encontrada.");

        var pedido = await _db.Pedidos.Include(p => p.Itens)
            .Where(p => p.Status == StatusPedido.Pago)
            .OrderByDescending(p => p.Id)
            .FirstOrDefaultAsync();

        bool exemplo = pedido == null;
        pedido ??= new Pedido
        {
            Id = 0,
            NomeCliente = "Teste QA",
            EmailCliente = "teste@tdstecnologia.com.br",
            TelefoneCliente = "5565999999999",
            Total = 590m,
            ValorRecebido = 531m,
            MetodoPagamento = "pix"
        };

        var (slug, nome) = exemplo ? ("teste-rastreamento", "Teste de rastreamento") : await ResolverCursoAsync(pedido);
        var valor = ValorPago(pedido);

        string meta;
        if (cfg.MetaConfigurado)
        {
            var code = string.IsNullOrWhiteSpace(cfg.MetaTestEventCode) ? "TEST80912" : cfg.MetaTestEventCode;
            var (ok, raw) = await EnviarMetaAsync(cfg, pedido, slug, nome, valor, code);
            meta = $"[{(ok ? "OK" : "FALHOU")}] {raw}";
        }
        else meta = "Meta não configurado (preencha Pixel + Token e marque \"Enviar compras pelo servidor\").";

        string ga4;
        if (cfg.Ga4Configurado)
        {
            var (ok, raw) = await EnviarGa4Async(cfg, pedido, slug, nome, valor, debug: true);
            ga4 = $"[{(ok ? "OK" : "FALHOU")}] {raw}";
        }
        else ga4 = "GA4 não configurado (preencha Measurement ID + API Secret e marque \"Enviar compras pelo servidor\").";

        return (meta, ga4);
    }

    // ── Meta Conversions API ────────────────────────────────────────────────
    private async Task<(bool ok, string raw)> EnviarMetaAsync(ConfiguracaoLoja cfg, Pedido pedido,
        string slug, string nome, decimal valor, string? testEventCode)
    {
        var (primeiro, sobrenome) = SepararNome(pedido.NomeCliente);
        var userData = new Dictionary<string, object?>
        {
            ["em"] = new[] { Sha256(pedido.EmailCliente.Trim().ToLowerInvariant()) },
            ["fn"] = new[] { Sha256(primeiro) },
            ["ln"] = new[] { Sha256(sobrenome) },
            ["country"] = new[] { Sha256("br") }
        };
        var fone = TelefoneNormalizado(pedido.TelefoneCliente);
        if (fone != null) userData["ph"] = new[] { Sha256(fone) };
        if (!string.IsNullOrWhiteSpace(pedido.Fbp)) userData["fbp"] = pedido.Fbp;
        if (!string.IsNullOrWhiteSpace(pedido.Fbc)) userData["fbc"] = pedido.Fbc;
        if (!string.IsNullOrWhiteSpace(pedido.ClienteIp)) userData["client_ip_address"] = pedido.ClienteIp;
        if (!string.IsNullOrWhiteSpace(pedido.ClienteUserAgent)) userData["client_user_agent"] = pedido.ClienteUserAgent;

        var evento = new Dictionary<string, object?>
        {
            ["event_name"] = "Purchase",
            ["event_time"] = new DateTimeOffset(pedido.PagoEm ?? DateTime.Now).ToUnixTimeSeconds(),
            ["event_id"] = $"purchase_{pedido.Id}",
            ["action_source"] = "website",
            ["event_source_url"] = $"https://www.tdstecnologia.com.br/Loja/Retorno/{pedido.Id}",
            ["user_data"] = userData,
            ["custom_data"] = new Dictionary<string, object?>
            {
                ["value"] = valor,
                ["currency"] = "BRL",
                ["content_ids"] = new[] { slug },
                ["content_name"] = nome,
                ["content_type"] = "product",
                ["num_items"] = 1,
                ["order_id"] = pedido.Id.ToString()
            }
        };

        var payload = new Dictionary<string, object?> { ["data"] = new[] { evento } };
        if (!string.IsNullOrWhiteSpace(testEventCode)) payload["test_event_code"] = testEventCode;

        var url = $"https://graph.facebook.com/{GraphVersao}/{cfg.MetaPixelId}/events" +
                  $"?access_token={Uri.EscapeDataString(cfg.MetaAccessToken!)}";
        var (sucesso, corpo) = await PostJsonAsync(url, payload);

        // Sucesso real = HTTP 2xx E events_received >= 1.
        var ok = sucesso && CampoInt(corpo, "events_received") >= 1;
        if (!ok) _logger.LogWarning("[TDS] Meta CAPI pedido {Id}: {Resp}", pedido.Id, corpo);
        return (ok, corpo);
    }

    // ── GA4 Measurement Protocol ────────────────────────────────────────────
    private async Task<(bool ok, string raw)> EnviarGa4Async(ConfiguracaoLoja cfg, Pedido pedido,
        string slug, string nome, decimal valor, bool debug)
    {
        var clientId = string.IsNullOrWhiteSpace(pedido.GaClientId) ? ClientIdAleatorio() : pedido.GaClientId!;
        var payload = new Dictionary<string, object?>
        {
            ["client_id"] = clientId,
            ["events"] = new[]
            {
                new Dictionary<string, object?>
                {
                    ["name"] = "purchase",
                    ["params"] = new Dictionary<string, object?>
                    {
                        ["transaction_id"] = pedido.Id.ToString(),
                        ["value"] = valor,
                        ["currency"] = "BRL",
                        ["payment_type"] = MapearMetodo(pedido.MetodoPagamento),
                        ["curso"] = slug,
                        ["items"] = new[]
                        {
                            new Dictionary<string, object?>
                            {
                                ["item_id"] = slug,
                                ["item_name"] = nome,
                                ["price"] = valor,
                                ["quantity"] = 1
                            }
                        }
                    }
                }
            }
        };

        var caminho = debug ? "debug/mp/collect" : "mp/collect";
        var url = $"https://www.google-analytics.com/{caminho}" +
                  $"?measurement_id={Uri.EscapeDataString(cfg.Ga4MeasurementId!)}" +
                  $"&api_secret={Uri.EscapeDataString(cfg.Ga4ApiSecret!)}";
        var (sucesso, corpo) = await PostJsonAsync(url, payload);
        // No endpoint normal, sucesso = 2xx (204 sem corpo). No debug, 2xx com validationMessages vazio.
        if (!sucesso) _logger.LogWarning("[TDS] GA4 MP pedido {Id}: {Resp}", pedido.Id, corpo);
        return (sucesso, string.IsNullOrWhiteSpace(corpo) ? "(sem corpo — 204 No Content)" : corpo);
    }

    // ── Auxiliares ──────────────────────────────────────────────────────────
    private static decimal ValorPago(Pedido p) => Math.Min(p.ValorRecebido ?? p.Total, p.Total);

    private async Task<(string slug, string nome)> ResolverCursoAsync(Pedido pedido)
    {
        var item = pedido.Itens.FirstOrDefault();
        if (pedido.Itens.Count > 1) return ("multiplos", $"{pedido.Itens.Count} itens");
        if (item == null) return (pedido.Id.ToString(), pedido.NomeCliente);
        if (item.PlanoAssinaturaId.HasValue) return ("tds-pass", "TDS Pass");
        if (item.CursoOnlineId.HasValue)
        {
            var c = await _db.CursosOnline.AsNoTracking().FirstOrDefaultAsync(x => x.Id == item.CursoOnlineId.Value);
            return (c?.Slug ?? item.CursoOnlineId.Value.ToString(), c?.Nome ?? item.Descricao ?? string.Empty);
        }
        return (item.Descricao, item.Descricao);
    }

    private static string MapearMetodo(string? metodo)
    {
        if (string.IsNullOrWhiteSpace(metodo)) return string.Empty;
        var m = metodo.ToLowerInvariant();
        if (m.Contains("pix")) return "pix";
        if (m.Contains("boleto")) return "boleto";
        if (m.Contains("credit") || m.Contains("card") || m.Contains("cart")) return "cartao";
        return m;
    }

    private static (string primeiro, string sobrenome) SepararNome(string? nome)
    {
        var limpo = (nome ?? string.Empty).Trim();
        if (limpo.Length == 0) return (string.Empty, string.Empty);
        var partes = limpo.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var primeiro = partes[0].ToLowerInvariant();
        var sobrenome = partes.Length > 1 ? string.Join(' ', partes.Skip(1)).ToLowerInvariant() : string.Empty;
        return (primeiro, sobrenome);
    }

    /// <summary>Telefone só com dígitos e com o 55 (Brasil) na frente. Null se vazio.</summary>
    private static string? TelefoneNormalizado(string? telefone)
    {
        var digitos = new string((telefone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digitos.Length == 0) return null;
        if (!digitos.StartsWith("55")) digitos = "55" + digitos;
        return digitos;
    }

    private static string Sha256(string valor)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(valor));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    /// <summary>client_id no formato do cookie _ga (duas partes numéricas), quando não há cookie.</summary>
    private static string ClientIdAleatorio()
    {
        var parte1 = Random.Shared.Next(100000000, int.MaxValue);
        var parte2 = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return $"{parte1}.{parte2}";
    }

    private async Task<(bool ok, string corpo)> PostJsonAsync(string url, object payload)
    {
        try
        {
            var client = _httpFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(15);
            var json = JsonSerializer.Serialize(payload);
            var resp = await client.PostAsync(url, new StringContent(json, Encoding.UTF8, "application/json"));
            var corpo = await resp.Content.ReadAsStringAsync();
            return (resp.IsSuccessStatusCode, corpo);
        }
        catch (Exception ex)
        {
            return (false, $"erro: {ex.Message}");
        }
    }

    private static int CampoInt(string json, string campo)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty(campo, out var v) && v.TryGetInt32(out var n)) return n;
        }
        catch { /* resposta não-JSON */ }
        return 0;
    }
}
