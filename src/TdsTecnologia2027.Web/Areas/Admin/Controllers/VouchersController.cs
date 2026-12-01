using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using TdsTecnologia2027.Web.Data;
using TdsTecnologia2027.Web.Models;

namespace TdsTecnologia2027.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Master")]
public class VouchersController : Controller
{
    private readonly ApplicationDbContext _db;

    public VouchersController(ApplicationDbContext db) => _db = db;

    // GET: Admin/Vouchers
    public async Task<IActionResult> Index()
    {
        var vouchers = await _db.Vouchers
            .Include(v => v.CursoOnline)
            .OrderByDescending(v => v.CriadoEm)
            .ToListAsync();
        return View(vouchers);
    }

    // GET: Admin/Vouchers/Create
    public async Task<IActionResult> Create()
    {
        await PopularCursosAsync();
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(TipoVoucher tipo = TipoVoucher.Acesso, int? cursoOnlineId = null,
        int quantidade = 1, int usosMaximos = 1, DateTime? validade = null, string? observacao = null,
        string? codigo = null, int? descontoPercentual = null)
    {
        usosMaximos = Math.Clamp(usosMaximos, 1, 100000);

        if (tipo == TipoVoucher.Desconto)
            return await CriarDescontoAsync(codigo, descontoPercentual, cursoOnlineId, usosMaximos, validade, observacao);

        // ── Voucher de ACESSO (fluxo original: curso obrigatório, código automático) ──
        var curso = cursoOnlineId.HasValue ? await _db.CursosOnline.FindAsync(cursoOnlineId.Value) : null;
        if (curso == null)
        {
            ModelState.AddModelError(string.Empty, "Selecione um curso válido.");
            await PopularCursosAsync();
            return View();
        }

        quantidade = Math.Clamp(quantidade, 1, 500);

        var gerados = new List<Voucher>();
        for (var i = 0; i < quantidade; i++)
        {
            gerados.Add(new Voucher
            {
                Codigo = await GerarCodigoUnicoAsync(),
                Tipo = TipoVoucher.Acesso,
                CursoOnlineId = curso.Id,
                UsosMaximos = usosMaximos,
                Validade = validade,
                Observacao = observacao?.Trim(),
                Ativo = true
            });
        }
        _db.Vouchers.AddRange(gerados);
        await _db.SaveChangesAsync();

        TempData["Sucesso"] = $"{quantidade} voucher(s) de acesso gerado(s) para o curso \"{curso.Nome}\".";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Cria um cupom de desconto % (código personalizado, curso opcional = global).</summary>
    private async Task<IActionResult> CriarDescontoAsync(string? codigo, int? descontoPercentual,
        int? cursoOnlineId, int usosMaximos, DateTime? validade, string? observacao)
    {
        var cod = (codigo ?? string.Empty).Trim().ToUpperInvariant();

        if (cod.Length < 3)
            ModelState.AddModelError(string.Empty, "Informe um código de cupom com ao menos 3 caracteres (ex.: PROMO20).");
        else if (cod.Length > 30)
            ModelState.AddModelError(string.Empty, "O código do cupom deve ter no máximo 30 caracteres.");
        else if (await _db.Vouchers.AnyAsync(v => v.Codigo == cod))
            ModelState.AddModelError(string.Empty, $"Já existe um voucher com o código \"{cod}\".");

        if (descontoPercentual is not (>= 1 and <= 100))
            ModelState.AddModelError(string.Empty, "O desconto deve ser um percentual entre 1 e 100.");

        // Curso opcional: em branco = cupom global. Se informado, precisa existir.
        CursoOnline? cursoAlvo = null;
        if (cursoOnlineId.HasValue)
        {
            cursoAlvo = await _db.CursosOnline.FindAsync(cursoOnlineId.Value);
            if (cursoAlvo == null)
                ModelState.AddModelError(string.Empty, "Curso selecionado inválido.");
        }

        if (!ModelState.IsValid)
        {
            await PopularCursosAsync();
            return View();
        }

        _db.Vouchers.Add(new Voucher
        {
            Codigo = cod,
            Tipo = TipoVoucher.Desconto,
            DescontoPercentual = descontoPercentual,
            CursoOnlineId = cursoAlvo?.Id, // null = global
            UsosMaximos = usosMaximos,
            Validade = validade,
            Observacao = observacao?.Trim(),
            Ativo = true
        });
        await _db.SaveChangesAsync();

        var escopo = cursoAlvo == null ? "qualquer curso / TDS Pass" : $"curso \"{cursoAlvo.Nome}\"";
        TempData["Sucesso"] = $"Cupom de desconto \"{cod}\" ({descontoPercentual}%) criado para {escopo}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id)
    {
        var v = await _db.Vouchers.FindAsync(id);
        if (v != null)
        {
            v.Ativo = !v.Ativo;
            await _db.SaveChangesAsync();
            TempData["Sucesso"] = $"Voucher {v.Codigo} {(v.Ativo ? "ativado" : "desativado")}.";
        }
        return RedirectToAction(nameof(Index));
    }

    // ── Helpers ─────────────────────────────────────────────────────────────
    private async Task PopularCursosAsync()
    {
        ViewBag.Cursos = new SelectList(
            await _db.CursosOnline.OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome");
    }

    private async Task<string> GerarCodigoUnicoAsync()
    {
        // Evita caracteres ambíguos (0/O, 1/I).
        const string alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        string Bloco(int n) => new(Enumerable.Range(0, n)
            .Select(_ => alfabeto[RandomNumberGenerator.GetInt32(alfabeto.Length)]).ToArray());

        for (var tentativa = 0; tentativa < 20; tentativa++)
        {
            var codigo = $"TDS-{Bloco(4)}-{Bloco(4)}";
            if (!await _db.Vouchers.AnyAsync(v => v.Codigo == codigo))
                return codigo;
        }
        // Fallback improvável: acrescenta mais entropia.
        return $"TDS-{Bloco(4)}-{Bloco(4)}-{Bloco(2)}";
    }
}
