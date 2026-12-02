using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;
using TdsTecnologia2027.Web.Models;

namespace TdsTecnologia2027.Web.Services;

/// <summary>
/// Barreiras anti-spam do formulário de contato, em camadas. Além do honeypot
/// (campo invisível "Website", tratado no HomeController), aqui ficam:
///  1) Filtro de links  — mensagem de contato com qualquer URL é spam.
///  2) Trava de tempo    — envio em menos de 3 s do carregamento da página é robô.
///  3) Limite por IP     — rajada de envios do mesmo IP é robô.
///  4) Heurística        — texto cirílico ou termos clássicos de golpe.
/// Quando algo é identificado como spam, o HomeController descarta em silêncio
/// (finge sucesso), para não ensinar o robô a driblar o filtro.
/// </summary>
public class AntiSpamService
{
    private const int SegundosMinimos = 3;           // mais rápido que isto = robô
    private const int MaxEnviosPorJanela = 3;         // por IP
    private static readonly TimeSpan JanelaIp = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ValidadeToken = TimeSpan.FromHours(12);

    private readonly IMemoryCache _cache;
    private readonly ITimeLimitedDataProtector _protector;
    private readonly ILogger<AntiSpamService> _logger;

    public AntiSpamService(IMemoryCache cache, IDataProtectionProvider dp, ILogger<AntiSpamService> logger)
    {
        _cache = cache;
        _protector = dp.CreateProtector("TDS.Contato.AntiSpam.v1").ToTimeLimitedDataProtector();
        _logger = logger;
    }

    // ── Detecção de links ────────────────────────────────────────────────────
    // Protocolo (http/https), "www.", ou domínio "nome.tld" com TLD comum. O
    // lookbehind (?<![@\w]) evita confundir um e-mail escrito na mensagem
    // (ex.: joao@empresa.com) com um link de spam — URL de golpe ainda é barrada.
    private static readonly Regex RegexLink = new(
        @"(https?://|www\.|(?<![@\w])[a-z0-9][a-z0-9\-]*\.(com|net|org|info|biz|io|co|me|app|dev|xyz|top|club|online|site|link|click|shop|store|live|vip|fun|icu|ru|ph|tk|ml|ga|cf|gq|br|us|uk)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // Caracteres cirílicos (russo etc.) — não ocorrem em contato legítimo em PT-BR.
    private static readonly Regex RegexCirilico = new(@"\p{IsCyrillic}",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Termos clássicos de golpe em inglês. Mensagem legítima em PT-BR não os traz.
    private static readonly string[] PalavrasSpam =
    {
        "earn $", "per month", "make money", "crypto", "bitcoin", "forex",
        "casino", "viagra", "cialis", "porn", "sex ", "seo service", "backlink",
        "loan offer", "investment opportunity", "work from home", "binary option",
        "telegra.ph"
    };

    /// <summary>Gera o token assinado do campo oculto de tempo (chamado ao renderizar a página).</summary>
    public string GerarTokenTempo()
    {
        var agora = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        return _protector.Protect(agora, ValidadeToken);
    }

    /// <summary>
    /// Avalia um envio de contato. Retorna (true, motivo) se for spam.
    /// Nunca lança: em dúvida (ex.: token ilegível), deixa passar para não perder lead real.
    /// </summary>
    public (bool EhSpam, string Motivo) Avaliar(ContatoForm form, string? ip, string? tokenTempo)
    {
        // 3) Limite por IP — conta TODA tentativa deste IP (mesmo as já suspeitas).
        if (!string.IsNullOrWhiteSpace(ip) && ip != "unknown")
        {
            var chave = "contato_ip_" + ip;
            var n = (_cache.TryGetValue(chave, out int atual) ? atual : 0) + 1;
            _cache.Set(chave, n, JanelaIp);
            if (n > MaxEnviosPorJanela)
                return (true, $"rajada ({n} envios/{JanelaIp.TotalMinutes:0}min)");
        }

        // 1) Links em qualquer campo de texto.
        if (RegexLink.IsMatch(form.Mensagem) || RegexLink.IsMatch(form.Nome) || RegexLink.IsMatch(form.Telefone))
            return (true, "link");

        // 4) Heurística de conteúdo.
        if (RegexCirilico.IsMatch(form.Mensagem) || RegexCirilico.IsMatch(form.Nome))
            return (true, "cirilico");

        var msgLower = form.Mensagem.ToLowerInvariant();
        foreach (var termo in PalavrasSpam)
            if (msgLower.Contains(termo, StringComparison.Ordinal))
                return (true, "termo:" + termo.Trim());

        // 2) Trava de tempo — só quando há token legível. Token ausente/forjado
        //    não derruba sozinho (outras camadas cobrem; evita perder lead real).
        if (!string.IsNullOrEmpty(tokenTempo))
        {
            try
            {
                var ms = long.Parse(_protector.Unprotect(tokenTempo), CultureInfo.InvariantCulture);
                var decorridoMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - ms;
                if (decorridoMs >= 0 && decorridoMs < SegundosMinimos * 1000)
                    return (true, $"rapido ({decorridoMs}ms)");
            }
            catch
            {
                // Token expirado/inválido: ignora esta camada.
            }
        }

        return (false, string.Empty);
    }
}
