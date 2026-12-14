using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TdsTecnologia2027.Web.Data;
using TdsTecnologia2027.Web.Models;

namespace TdsTecnologia2027.Web.Controllers;

/// <summary>
/// Hotsites de venda por curso (páginas estáticas em wwwroot/curso/{slug}/,
/// para divulgar no Instagram). Esta rota só deixa a URL limpa, sem a barra
/// final: /curso/{slug} → /curso/{slug}/ (onde o index.html estático é servido).
///
/// /api/hotsite/{slug} devolve os dados do curso cadastrados no Admin (nome,
/// descrições, carga horária, preço, módulos e aulas) para os hotsites
/// dinâmicos montarem a página: mudou no Admin, o hotsite acompanha.
/// Não expõe os links dos vídeos (só títulos e durações), exceto as 2 primeiras
/// aulas (campo aulasGratis), liberadas de propósito como amostra no hotsite.
/// </summary>
public class HotsiteController : Controller
{
    private const int DescontoPixPct = 10;
    private const int ParcelasMax = 10;
    private static readonly CultureInfo PtBr = new("pt-BR");

    private readonly ApplicationDbContext _db;
    private readonly IMemoryCache _cache;

    public HotsiteController(ApplicationDbContext db, IMemoryCache cache)
    {
        _db = db;
        _cache = cache;
    }

    [HttpGet("/curso/{slug}")]
    public IActionResult Index(string slug) => RedirectPermanent($"/curso/{slug}/");

    [HttpGet("/api/hotsite/{slug}")]
    [ResponseCache(Duration = 60, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> Dados(string slug)
    {
        if (string.IsNullOrWhiteSpace(slug) || slug.Length > 80)
            return NotFound();

        var chave = "hotsite_dados:" + slug.ToLowerInvariant();
        if (_cache.TryGetValue(chave, out object? pronto) && pronto is not null)
            return Json(pronto);

        var curso = await _db.CursosOnline.AsNoTracking()
            .Where(c => c.Slug == slug && c.Status == StatusCursoOnline.Publicado)
            .Select(c => new
            {
                c.Nome,
                c.DescricaoCurta,
                c.DescricaoCompleta,
                c.Categoria,
                c.Instrutor,
                c.CargaHoraria,
                c.Certificado,
                c.AVenda,
                c.Preco,
                c.PrecoDe,
                Modulos = c.Modulos
                    .OrderBy(m => m.Ordem).ThenBy(m => m.Id)
                    .Select(m => new
                    {
                        m.Titulo,
                        Aulas = m.Licoes
                            .OrderBy(l => l.Ordem).ThenBy(l => l.Id)
                            .Select(l => new { l.Titulo, l.Duracao, l.UrlVideoVimeo })
                            .ToList()
                    })
                    .ToList(),
                Materiais = c.Materiais.Count()
            })
            .FirstOrDefaultAsync();

        if (curso is null)
            return NotFound();

        var totalAulas = curso.Modulos.Sum(m => m.Aulas.Count);
        var totalMinutos = curso.Modulos.Sum(m => m.Aulas.Sum(a => a.Duracao));
        var temDe = curso.PrecoDe is decimal de && de > curso.Preco;

        // Aulas liberadas: APENAS as 2 primeiras aulas (na ordem) que tenham vídeo
        // válido no Vimeo. Só estas têm o ID exposto; as demais nunca saem na API.
        var aulasGratis = curso.Modulos
            .SelectMany(m => m.Aulas)
            .Select(a => new { a.Titulo, Vimeo = ParseVimeo(a.UrlVideoVimeo) })
            .Where(a => a.Vimeo is not null)
            .Take(2)
            .Select(a => new { titulo = a.Titulo, vimeoId = a.Vimeo!.Value.id, vimeoHash = a.Vimeo!.Value.hash })
            .ToList();

        var dados = new
        {
            slug,
            nome = curso.Nome,
            descricaoCurta = curso.DescricaoCurta,
            descricaoCompleta = curso.DescricaoCompleta,
            categoria = curso.Categoria,
            instrutor = curso.Instrutor,
            cargaHoraria = curso.CargaHoraria,
            certificado = curso.Certificado,
            aVenda = curso.AVenda,
            preco = curso.Preco,
            precoDe = temDe ? curso.PrecoDe : null,
            // Textos já formatados em pt-BR (mesma regra do PrecoHotsiteService).
            precoTexto = curso.Preco.ToString("N2", PtBr),
            precoDeTexto = temDe ? curso.PrecoDe!.Value.ToString("N2", PtBr) : null,
            parcelas = ParcelasMax,
            parcelaTexto = Parcela(curso.Preco / ParcelasMax),
            pixTexto = decimal.Round(curso.Preco * (100 - DescontoPixPct) / 100m, 2).ToString("N2", PtBr),
            totalModulos = curso.Modulos.Count,
            totalAulas,
            totalMinutos,
            temMaterial = curso.Materiais > 0,
            modulos = curso.Modulos.Select(m => new
            {
                titulo = m.Titulo,
                aulas = m.Aulas.Select(a => new { titulo = a.Titulo, duracao = a.Duracao })
            }),
            aulasGratis
        };

        _cache.Set(chave, (object)dados, TimeSpan.FromSeconds(60));
        return Json(dados);
    }

    private static string Parcela(decimal v)
    {
        var s = v.ToString("N2", PtBr);
        return s.EndsWith(",00", StringComparison.Ordinal) ? s[..^3] : s;
    }

    /// <summary>
    /// Extrai o ID numérico do Vimeo e, quando houver, o hash de privacidade,
    /// aceitando URL completa (vimeo.com/123, player.vimeo.com/video/123?h=abc,
    /// vimeo.com/123/abc) ou só o número. Devolve null se não houver ID.
    /// </summary>
    private static (string id, string? hash)? ParseVimeo(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var idMatch = System.Text.RegularExpressions.Regex.Match(url, @"\d{6,}");
        if (!idMatch.Success) return null;
        var id = idMatch.Value;
        var hashMatch = System.Text.RegularExpressions.Regex.Match(
            url, @"(?:[?&]h=|/" + id + @"/)([0-9A-Za-z]+)");
        var hash = hashMatch.Success ? hashMatch.Groups[1].Value : null;
        return (id, hash);
    }
}
