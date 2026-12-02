using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TdsTecnologia2027.Web.Data;
using TdsTecnologia2027.Web.Models;
using TdsTecnologia2027.Web.Services;

namespace TdsTecnologia2027.Web.Controllers;

public class HomeController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IEmailSender _emailSender;
    private readonly AntiSpamService _antiSpam;
    private readonly ILogger<HomeController> _logger;

    public HomeController(ApplicationDbContext db, IEmailSender emailSender,
        AntiSpamService antiSpam, ILogger<HomeController> logger)
    {
        _db = db;
        _emailSender = emailSender;
        _antiSpam = antiSpam;
        _logger = logger;
    }

    public async Task<IActionResult> Index()
    {
        // Cursos presenciais ativos, ordenados por data de início (mais próxima
        // primeiro); cursos sem data definida vão ao final.
        var presenciais = await _db.Cursos
            .AsNoTracking()
            .Where(c => c.Ativo)
            .OrderBy(c => c.DataInicio == null)
            .ThenBy(c => c.DataInicio)
            .ThenBy(c => c.Id)
            .ToListAsync();

        // Cursos online publicados e à venda, com módulos/aulas (para o modal).
        var online = await _db.CursosOnline
            .AsNoTracking()
            .Where(c => c.AVenda && c.Status == StatusCursoOnline.Publicado)
            .Include(c => c.Modulos.OrderBy(m => m.Ordem))
                .ThenInclude(m => m.Licoes.OrderBy(l => l.Ordem))
            .OrderBy(c => c.Ordem)
            .ThenBy(c => c.Nome)
            .ToListAsync();

        // Plano de assinatura ativo (TDS Pass) — fonte do preço exibido na vitrine.
        var plano = await _db.Planos.AsNoTracking()
                        .FirstOrDefaultAsync(p => p.Slug == "tds-pass" && p.Ativo)
                    ?? await _db.Planos.AsNoTracking().FirstOrDefaultAsync(p => p.Ativo);

        return View(new HomeViewModel
        {
            CursosOnline = online,
            CursosPresenciais = presenciais,
            PlanoPass = plano,
            ContatoToken = _antiSpam.GerarTokenTempo()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Contato(ContatoForm form)
    {
        const string msgSucesso = "Mensagem enviada com sucesso! Em breve entraremos em contato.";
        const string msgInvalido = "Por favor, preencha todos os campos corretamente.";
        const string msgErro = "Não foi possível enviar sua mensagem agora. " +
            "Tente novamente mais tarde ou fale conosco pelo WhatsApp.";

        // Honeypot anti-spam: se o campo invisível "Website" vier preenchido,
        // é um robô. Fingimos sucesso e descartamos a mensagem.
        if (!string.IsNullOrWhiteSpace(form.Website))
        {
            _logger.LogInformation("[TDS] Contato descartado (honeypot).");
            return ResultadoContato(true, msgSucesso);
        }

        // Camadas anti-spam (link, tempo, rajada de IP, conteúdo). Spam identificado
        // é descartado em silêncio (fingimos sucesso), para não ensinar o robô.
        var (ehSpam, motivo) = _antiSpam.Avaliar(form, IpDoCliente(), form.Ts);
        if (ehSpam)
        {
            _logger.LogInformation("[TDS] Contato descartado (anti-spam: {Motivo}).", motivo);
            return ResultadoContato(true, msgSucesso);
        }

        if (!ModelState.IsValid)
            return ResultadoContato(false, msgInvalido);

        try
        {
            await _emailSender.EnviarContatoAsync(form);
            return ResultadoContato(true, msgSucesso);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[TDS] Falha ao enviar e-mail de contato.");
            return ResultadoContato(false, msgErro);
        }
    }

    /// <summary>
    /// Responde ao formulário de contato. Para envios AJAX (feito pelo template Canvas),
    /// devolve JSON no formato { alert, message } que o template espera. Para envios
    /// normais (sem JavaScript), faz redirect com mensagem em TempData.
    /// </summary>
    /// <summary>
    /// IP real do cliente. Atrás do proxy do Azure, o IP vem no cabeçalho
    /// X-Forwarded-For (primeiro da lista); fallback para a conexão direta.
    /// </summary>
    private string IpDoCliente()
    {
        var xff = Request.Headers["X-Forwarded-For"].ToString();
        if (!string.IsNullOrWhiteSpace(xff))
        {
            var primeiro = xff.Split(',')[0].Trim();
            // Azure às vezes acrescenta ":porta" ao IPv4 — remove.
            var corte = primeiro.LastIndexOf(':');
            if (corte > 0 && primeiro.IndexOf(':') == corte) // só 1 ":" = IPv4:porta
                primeiro = primeiro[..corte];
            if (!string.IsNullOrWhiteSpace(primeiro))
                return primeiro;
        }
        return HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }

    private IActionResult ResultadoContato(bool sucesso, string mensagem)
    {
        var ehAjax = string.Equals(
            Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);

        if (ehAjax)
            return Json(new { alert = sucesso ? "success" : "error", message = mensagem });

        TempData[sucesso ? "ContatoSucesso" : "ContatoErro"] = mensagem;
        return RedirectToAction(nameof(Index), "Home", null, "q-contact");
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
