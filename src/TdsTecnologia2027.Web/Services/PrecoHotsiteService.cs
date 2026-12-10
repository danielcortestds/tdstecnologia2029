using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TdsTecnologia2027.Web.Data;

namespace TdsTecnologia2027.Web.Services;

/// <summary>Preço de um curso vindo do banco (base para os valores exibidos).</summary>
public record PrecoCurso(decimal Preco, decimal? PrecoDe);

/// <summary>
/// Torna os preços dos hotsites estáticos (wwwroot/curso/{slug}/index.html)
/// dinâmicos: lê o preço do curso no banco e injeta no HTML em tempo de
/// requisição, substituindo os números marcados com &lt;span data-tp="..."&gt;.
///
/// Chaves de marcação:
///   parc = parcela (Preço/10)   tot = total (Preço)
///   pix  = Preço × 0,9 (10% off) de  = Preço "de" riscado (só do banco, se houver)
///
/// Preço "de": se o curso não tiver PrecoDe no banco (ou ele não for maior que o
/// Preço), o bloco "De R$ ... por" é removido da página — não fica valor fixo do HTML.
///
/// Se o curso não existir no banco, estiver com Preço 0 ou algo falhar, o HTML
/// é devolvido inalterado — o valor escrito no arquivo serve de fallback, então
/// a página nunca quebra nem mostra marcador cru.
/// </summary>
public class PrecoHotsiteService
{
    private const int DescontoPixPct = 10;
    private const int ParcelasMax = 10;
    private const string ChaveCache = "hotsite_precos_map";
    private static readonly CultureInfo PtBr = new("pt-BR");

    private readonly ApplicationDbContext _db;
    private readonly IMemoryCache _cache;

    public PrecoHotsiteService(ApplicationDbContext db, IMemoryCache cache)
    {
        _db = db;
        _cache = cache;
    }

    /// <summary>Mapa slug → preço, de todos os cursos online. Cacheado por 60 s.</summary>
    public async Task<IReadOnlyDictionary<string, PrecoCurso>> ObterMapaAsync()
    {
        if (_cache.TryGetValue(ChaveCache, out IReadOnlyDictionary<string, PrecoCurso>? map) && map is not null)
            return map;

        var dict = await _db.CursosOnline.AsNoTracking()
            .Select(c => new { c.Slug, c.Preco, c.PrecoDe })
            .ToDictionaryAsync(c => c.Slug, c => new PrecoCurso(c.Preco, c.PrecoDe));

        IReadOnlyDictionary<string, PrecoCurso> ro = dict;
        _cache.Set(ChaveCache, ro, TimeSpan.FromSeconds(60));
        return ro;
    }

    // ── Formatação (pt-BR) ────────────────────────────────────────────────────
    private static string Cheio(decimal v) => v.ToString("N2", PtBr);                  // 1.290,00
    private static string Parcela(decimal v)                                           // 39  /  19,90
    {
        var s = v.ToString("N2", PtBr);
        return s.EndsWith(",00", StringComparison.Ordinal) ? s[..^3] : s;
    }

    private static readonly Regex RegexSpan =
        new(@"<span data-tp=""(parc|tot|pix|de)"">[^<]*</span>", RegexOptions.Compiled);

    // Elemento que envolve o preço "de" (ex.: <small>De R$ <span data-tp="de">990,00</span> por</small>
    // ou <div class="price-was">de <s>R$ <span data-tp="de">990</span></s></div>).
    private static readonly Regex RegexBlocoDe =
        new(@"<(small|div)\b[^>]*>[^<]*(?:<s>)?[^<]*<span data-tp=""de"">[^<]*</span>[^<]*(?:</s>)?[^<]*</\1>", RegexOptions.Compiled);

    /// <summary>Extrai o slug do curso do primeiro data-curso="..." do HTML (null se não houver).</summary>
    public static string? ExtrairSlug(string html)
    {
        var m = Regex.Match(html, @"data-curso=""([^""]+)""");
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>Devolve o HTML com os preços do curso injetados (ou inalterado em caso de falta de dado).</summary>
    public string Injetar(string html, string slug, PrecoCurso? preco)
    {
        if (preco is null || preco.Preco <= 0)
            return html;

        var parc = Parcela(preco.Preco / ParcelasMax);
        var tot = Cheio(preco.Preco);
        var pix = Cheio(decimal.Round(preco.Preco * (100 - DescontoPixPct) / 100m, 2));
        var deStr = (preco.PrecoDe is decimal de && de > preco.Preco) ? Cheio(de) : null;

        // Sem preço "de" no banco → tira o bloco riscado (não usa o valor escrito no HTML).
        if (deStr is null)
            html = RegexBlocoDe.Replace(html, string.Empty);

        html = RegexSpan.Replace(html, m =>
        {
            var key = m.Groups[1].Value;
            var val = key switch
            {
                "parc" => parc,
                "tot" => tot,
                "pix" => pix,
                "de" => deStr,
                _ => null
            };
            return val is null ? m.Value : $"<span data-tp=\"{key}\">{val}</span>";
        });

        // Atributo data-curso-valor (usado no rastreamento begin_checkout) do próprio slug.
        var valorAttr = preco.Preco.ToString("0.00", CultureInfo.InvariantCulture);
        var regexAttr = new Regex(
            $@"(data-curso=""{Regex.Escape(slug)}""[^>]*?data-curso-valor="")[^""]*("")");
        html = regexAttr.Replace(html, m => m.Groups[1].Value + valorAttr + m.Groups[2].Value);

        return html;
    }
}
