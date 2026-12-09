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
    // Endpoint do dashboard de vendas (Google Apps Script). Não é segredo; pode ser
    // trocado por TDS_VENDAS_URL. O token (TDS_VENDAS_TOKEN) é segredo e só vem do Azure.
    private const string VendasUrlPadrao =
        "https://script.google.com/macros/s/AKfycbw0v0qptJjZMBcyLuipqvpPoCpnSc97wVekVkyXBeZFuzvCVlsX8hPMdn-g7x6CbAA/exec";

    private readonly ApplicationDbContext _db;
    private readonly IHttpClientFactory _httpFactory;
    private readonly IConfiguration _config;
    private readonly ILogger<ConversaoServerService> _logger;

    public ConversaoServerService(IHttpClientFactory httpFactory, ApplicationDbContext db,
        IConfiguration config, ILogger<ConversaoServerService> logger)
    {
        _httpFactory = httpFactory;
        _db = db;
        _config = config;
        _logger = logger;
    }

    // ── Resolução das credenciais: variável de ambiente (Azure) tem precedência
    //    sobre o campo do admin (banco). Pixel/Measurement caem para o padrão público.
    private string? Env(string chave)
    {
        var v = _config[chave];
        return string.IsNullOrWhiteSpace(v) ? null : v.Trim();
    }
    private string? MetaToken(ConfiguracaoLoja c) => Env("META_ACCESS_TOKEN") ?? Vazio(c.MetaAccessToken);
    private string? Ga4Secret(ConfiguracaoLoja c) => Env("GA4_API_SECRET") ?? Vazio(c.Ga4ApiSecret);
    private string? CodigoTeste(ConfiguracaoLoja c) => Env("META_TEST_EVENT_CODE") ?? Vazio(c.MetaTestEventCode);
    private string MetaPixel(ConfiguracaoLoja c) => Env("META_PIXEL_ID") ?? Vazio(c.MetaPixelId) ?? "450790783403853";
    private string Ga4Measurement(ConfiguracaoLoja c) => Env("GA4_MEASUREMENT_ID") ?? Vazio(c.Ga4MeasurementId) ?? "G-8CSWJ5JRJE";
    // Envio ligado para um canal quando há credencial: via env (modo do consultor) ou
    // via admin com o interruptor marcado.
    private bool MetaLigado(ConfiguracaoLoja c) => !string.IsNullOrWhiteSpace(MetaToken(c))
        && (Env("META_ACCESS_TOKEN") != null || c.RastreamentoServidorAtivo);
    private bool Ga4Ligado(ConfiguracaoLoja c) => !string.IsNullOrWhiteSpace(Ga4Secret(c))
        && (Env("GA4_API_SECRET") != null || c.RastreamentoServidorAtivo);
    // Planilha de vendas: ligada quando há o token (só via Azure). URL com padrão embutido.
    private string? VendasToken() => Env("TDS_VENDAS_TOKEN");
    private string VendasUrl() => Env("TDS_VENDAS_URL") ?? VendasUrlPadrao;
    private bool PlanilhaLigada() => !string.IsNullOrWhiteSpace(VendasToken());
    private static string? Vazio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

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
            if (pedido.EnvioServerTentativas >= MaxTentativas) return;

            var cfg = await _db.ConfiguracoesLoja.AsNoTracking().FirstOrDefaultAsync() ?? new ConfiguracaoLoja();
            var metaPend = MetaLigado(cfg) && pedido.MetaCapiEnviadoEm == null;
            var ga4Pend = Ga4Ligado(cfg) && pedido.Ga4MpEnviadoEm == null;
            var planilhaPend = PlanilhaLigada() && pedido.PlanilhaVendaEnviadoEm == null;
            if (!metaPend && !ga4Pend && !planilhaPend) return;

            pedido.EnvioServerTentativas++;

            var (slug, nome) = await ResolverCursoAsync(pedido);
            var valor = ValorPago(pedido);

            if (metaPend)
            {
                // Envio de PRODUÇÃO nunca anexa test_event_code: a compra real conta
                // como conversão de produção no Meta. O test code só existe no teste
                // sintético (TestarAsync / DiagRastreamento), nunca numa compra real.
                var (ok, _) = await EnviarMetaAsync(cfg, pedido, slug, nome, valor, testEventCode: null);
                if (ok) pedido.MetaCapiEnviadoEm = DateTime.Now;
            }
            if (ga4Pend)
            {
                var (ok, _) = await EnviarGa4Async(cfg, pedido, slug, nome, valor, debug: false);
                if (ok) pedido.Ga4MpEnviadoEm = DateTime.Now;
            }
            if (planilhaPend)
            {
                // Dashboard de vendas (planilha): fire-and-forget. ok ou duplicado = feito.
                var (ok, _) = await EnviarPlanilhaVendaAsync(pedido, slug, nome, valor);
                if (ok) pedido.PlanilhaVendaEnviadoEm = DateTime.Now;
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
        var cfg = await _db.ConfiguracoesLoja.AsNoTracking().FirstOrDefaultAsync() ?? new ConfiguracaoLoja();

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
        if (!string.IsNullOrWhiteSpace(MetaToken(cfg)))
        {
            // No teste, sempre manda test_event_code (do env, do admin, ou TEST80912).
            var code = CodigoTeste(cfg) ?? "TEST80912";
            var (ok, raw) = await EnviarMetaAsync(cfg, pedido, slug, nome, valor, code);
            meta = $"[{(ok ? "OK" : "FALHOU")}] {raw}";
        }
        else meta = "Meta não configurado (defina META_ACCESS_TOKEN no Azure, ou o token no admin).";

        string ga4;
        if (!string.IsNullOrWhiteSpace(Ga4Secret(cfg)))
        {
            var (ok, raw) = await EnviarGa4Async(cfg, pedido, slug, nome, valor, debug: true);
            ga4 = $"[{(ok ? "OK" : "FALHOU")}] {raw}";
        }
        else ga4 = "GA4 não configurado (defina GA4_API_SECRET no Azure, ou a chave no admin).";

        return (meta, ga4);
    }

    /// <summary>
    /// Chave de acesso dos endpoints de diagnóstico, INDEPENDENTE do envio ao Meta.
    /// Vem de DIAG_RASTREAMENTO_KEY (Azure); durante a transição ainda aceita o
    /// META_TEST_EVENT_CODE como fallback. Assim dá para apagar o test code — deixando
    /// o envio de produção limpo — sem perder o diagnóstico, bastando ter a chave própria.
    /// </summary>
    public async Task<string?> ChaveDiagAsync()
    {
        var cfg = await _db.ConfiguracoesLoja.AsNoTracking().FirstOrDefaultAsync() ?? new ConfiguracaoLoja();
        return ChaveDiag(cfg);
    }

    private string? ChaveDiag(ConfiguracaoLoja c) => Env("DIAG_RASTREAMENTO_KEY") ?? Env("META_TEST_EVENT_CODE");

    /// <summary>
    /// Estado da configuração do rastreamento pelo servidor, para confirmar "produção
    /// limpa" antes de uma compra real. Não expõe segredos — só IDs públicos e flags.
    /// </summary>
    public async Task<object> StatusAsync()
    {
        var cfg = await _db.ConfiguracoesLoja.AsNoTracking().FirstOrDefaultAsync() ?? new ConfiguracaoLoja();
        return new
        {
            metaLigado = MetaLigado(cfg),
            ga4Ligado = Ga4Ligado(cfg),
            // Garantia de código: o envio de PRODUÇÃO nunca anexa test_event_code.
            envioProducaoSemTestCode = true,
            // Informativo (só afeta o teste sintético, nunca a compra real):
            metaTestEventCodePresente = Env("META_TEST_EVENT_CODE") != null,
            chaveDiagConfigurada = !string.IsNullOrWhiteSpace(ChaveDiag(cfg)),
            planilhaVendasLigada = PlanilhaLigada(),
            pixel = MetaPixel(cfg),
            measurement = Ga4Measurement(cfg)
        };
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

        var url = $"https://graph.facebook.com/{GraphVersao}/{MetaPixel(cfg)}/events" +
                  $"?access_token={Uri.EscapeDataString(MetaToken(cfg)!)}";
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
        var parametros = new Dictionary<string, object?>
        {
            ["transaction_id"] = pedido.Id.ToString(),
            ["value"] = valor,
            ["currency"] = "BRL",
            ["payment_type"] = MapearMetodo(pedido.MetodoPagamento),
            ["curso"] = slug,
            // engagement_time_msec + session_id: necessários para o GA4 atribuir a compra
            // à mesma sessão/origem de campanha do navegador (Measurement Protocol).
            ["engagement_time_msec"] = 1,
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
        };
        // session_id capturado do cookie _ga_8CSWJ5JRJE no checkout (só quando houver).
        if (!string.IsNullOrWhiteSpace(pedido.GaSessionId)) parametros["session_id"] = pedido.GaSessionId;

        var payload = new Dictionary<string, object?>
        {
            ["client_id"] = clientId,
            ["events"] = new[]
            {
                new Dictionary<string, object?>
                {
                    ["name"] = "purchase",
                    ["params"] = parametros
                }
            }
        };

        var caminho = debug ? "debug/mp/collect" : "mp/collect";
        var url = $"https://www.google-analytics.com/{caminho}" +
                  $"?measurement_id={Uri.EscapeDataString(Ga4Measurement(cfg))}" +
                  $"&api_secret={Uri.EscapeDataString(Ga4Secret(cfg)!)}";
        var (sucesso, corpo) = await PostJsonAsync(url, payload);
        // No endpoint normal, sucesso = 2xx (204 sem corpo). No debug, 2xx com validationMessages vazio.
        if (!sucesso) _logger.LogWarning("[TDS] GA4 MP pedido {Id}: {Resp}", pedido.Id, corpo);
        return (sucesso, string.IsNullOrWhiteSpace(corpo) ? "(sem corpo — 204 No Content)" : corpo);
    }

    // ── Dashboard de vendas (planilha Google via Apps Script) ────────────────
    private async Task<(bool ok, string raw)> EnviarPlanilhaVendaAsync(Pedido pedido, string slug, string nome, decimal valor)
    {
        var corpo = new Dictionary<string, object?>
        {
            ["token"] = VendasToken(),
            ["pedido"] = pedido.Id.ToString(),
            ["data_hora"] = new DateTimeOffset(pedido.PagoEm ?? DateTime.Now).ToString("yyyy-MM-ddTHH:mm:sszzz"),
            ["curso_slug"] = slug,
            ["curso_nome"] = nome,
            ["valor"] = valor,
            ["forma_pagamento"] = MapearMetodo(pedido.MetodoPagamento),
            ["status"] = "aprovado",
            ["utm_source"] = pedido.UtmSource ?? "",
            ["utm_medium"] = pedido.UtmMedium ?? "",
            ["utm_campaign"] = pedido.UtmCampaign ?? "",
            ["utm_content"] = pedido.UtmContent ?? "",
            ["utm_term"] = pedido.UtmTerm ?? "",
            ["ga_client_id"] = pedido.GaClientId ?? "",
            ["ga_session_id"] = pedido.GaSessionId ?? ""
        };
        var (ok, resp) = await PostPlanilhaAsync(corpo);
        if (!ok) _logger.LogWarning("[TDS] Planilha venda pedido {Id}: {Resp}", pedido.Id, resp);
        return (ok, resp);
    }

    /// <summary>
    /// Teste pedido pelo consultor: envia {pedido:"TESTE-DEV", status:"teste"} e
    /// devolve a resposta crua. Não marca nada. (A linha de teste o consultor apaga.)
    /// </summary>
    public async Task<string> TestarPlanilhaAsync()
    {
        if (!PlanilhaLigada()) return "Planilha não configurada (defina TDS_VENDAS_TOKEN no Azure).";
        var corpo = new Dictionary<string, object?>
        {
            ["token"] = VendasToken(),
            ["pedido"] = "TESTE-DEV",
            ["status"] = "teste",
            ["curso_slug"] = "teste-dev",
            ["curso_nome"] = "Teste de integracao",
            ["valor"] = 0,
            ["forma_pagamento"] = "pix"
        };
        var (ok, resp) = await PostPlanilhaAsync(corpo);
        return $"[{(ok ? "OK" : "FALHOU")}] {resp}";
    }

    /// <summary>
    /// Envio retroativo: todos os pedidos pagos a partir de <paramref name="desde"/>.
    /// O endpoint ignora repetidos (duplicado), então é seguro reenviar. Marca a flag.
    /// </summary>
    public async Task<object> ReenviarPlanilhaDesdeAsync(DateTime desde)
    {
        if (!PlanilhaLigada()) return new { ok = false, mensagem = "Planilha não configurada (defina TDS_VENDAS_TOKEN no Azure)." };
        var pedidos = await _db.Pedidos.Include(p => p.Itens)
            .Where(p => p.Status == StatusPedido.Pago && p.PagoEm != null && p.PagoEm >= desde)
            .OrderBy(p => p.Id).ToListAsync();
        int enviados = 0, duplicados = 0, falhas = 0;
        var detalhes = new List<object>();
        foreach (var pedido in pedidos)
        {
            var (slug, nome) = await ResolverCursoAsync(pedido);
            var valor = ValorPago(pedido);
            var (ok, resp) = await EnviarPlanilhaVendaAsync(pedido, slug, nome, valor);
            var dup = CampoBool(resp, "duplicado");
            if (ok)
            {
                pedido.PlanilhaVendaEnviadoEm ??= DateTime.Now;
                if (dup) duplicados++; else enviados++;
            }
            else falhas++;
            detalhes.Add(new { pedido = pedido.Id, ok, duplicado = dup });
        }
        await _db.SaveChangesAsync();
        return new { ok = true, desde, total = pedidos.Count, enviados, duplicados, falhas, detalhes };
    }

    private async Task<(bool ok, string raw)> PostPlanilhaAsync(object corpo)
    {
        try
        {
            var client = _httpFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(10);
            var json = JsonSerializer.Serialize(corpo);
            // text/plain: o Apps Script lê e.postData.contents; o cliente segue o 302
            // do Google por padrão (AllowAutoRedirect) para ler a resposta JSON.
            var resp = await client.PostAsync(VendasUrl(), new StringContent(json, Encoding.UTF8, "text/plain"));
            var texto = await resp.Content.ReadAsStringAsync();
            var ok = resp.IsSuccessStatusCode && CampoBool(texto, "ok");
            return (ok, string.IsNullOrWhiteSpace(texto) ? "(sem corpo)" : texto);
        }
        catch (Exception ex)
        {
            return (false, $"erro: {ex.Message}");
        }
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

    private static bool CampoBool(string json, string campo)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.True) return true;
        }
        catch { /* resposta não-JSON */ }
        return false;
    }
}
