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
/// Não expõe os links dos vídeos (só títulos e durações).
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
                            .Select(l => new { l.Titulo, l.Duracao })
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
            })
        };

        _cache.Set(chave, (object)dados, TimeSpan.FromSeconds(60));
        return Json(dados);
    }

    private static string Parcela(decimal v)
    {
        var s = v.ToString("N2", PtBr);
        return s.EndsWith(",00", StringComparison.Ordinal) ? s[..^3] : s;
    }
}
