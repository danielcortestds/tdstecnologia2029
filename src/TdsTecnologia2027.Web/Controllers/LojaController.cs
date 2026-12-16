using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TdsTecnologia2027.Web.Data;
using TdsTecnologia2027.Web.Models;
using TdsTecnologia2027.Web.Services;

namespace TdsTecnologia2027.Web.Controllers;

/// <summary>
/// Loja de cursos online: carrinho, checkout (InfinitePay), retorno e webhook
/// de confirmação de pagamento (com liberação automática de acesso). Público.
/// </summary>
public class LojaController : Controller
{
    private readonly CarrinhoService _carrinho;
    private readonly CupomService _cupom;
    private readonly InfinitePayService _infinite;
    private readonly MatriculaService _matricula;
    private readonly IEmailSender _email;
    private readonly ConversaoServerService _conversao;
    private readonly ApplicationDbContext _db;
    private readonly ILogger<LojaController> _logger;
    private readonly IConfiguration _config;

    public LojaController(
        CarrinhoService carrinho, CupomService cupom, InfinitePayService infinite, MatriculaService matricula,
        IEmailSender email, ConversaoServerService conversao, ApplicationDbContext db, ILogger<LojaController> logger,
        IConfiguration config)
    {
        _config = config;
        _carrinho = carrinho;
        _cupom = cupom;
        _infinite = infinite;
        _matricula = matricula;
        _email = email;
        _conversao = conversao;
        _db = db;
        _logger = logger;
    }

    // ── Carrinho (AJAX) ────────────────────────────────────────────────────
    [HttpPost]
    public async Task<IActionResult> Adicionar(int id)
    {
        var ok = await _carrinho.AdicionarAsync(id);
        return await EstadoJson(ok, ok ? "Curso adicionado ao carrinho." : "Curso indisponível.");
    }

    [HttpPost]
    public async Task<IActionResult> Remover(int id)
    {
        _carrinho.Remover(id);
        return await EstadoJson(true, "Removido do carrinho.");
    }

    [HttpPost]
    public async Task<IActionResult> Limpar()
    {
        _carrinho.Limpar();
        return await EstadoJson(true, "Carrinho esvaziado.");
    }

    [HttpGet]
    public async Task<IActionResult> Mini() => await EstadoJson(true, null);

    // ── Cupom de desconto ────────────────────────────────────────────────────
    /// <summary>
    /// Aplica (ou remove, se vazio) um cupom de desconto ao carrinho do checkout.
    /// Guarda o código na sessão e devolve os totais recalculados para a página
    /// atualizar ao vivo. Chamado por AJAX na tela de checkout.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> AplicarCupom(string? codigo)
    {
        var pt = new System.Globalization.CultureInfo("pt-BR");
        var itens = await _carrinho.ItensAsync();
        var original = itens.Sum(i => i.Preco);

        // Vazio = remover o cupom.
        if (string.IsNullOrWhiteSpace(codigo))
        {
            _carrinho.AplicarCupom(null);
            return Json(new { ok = true, aplicado = false, mensagem = "",
                total = original, totalFormatado = original.ToString("C", pt),
                parcelaFormatada = (original / 10m).ToString("C", pt),
                pixFormatado = (original * 0.9m).ToString("C", pt) });
        }

        var cupom = await _cupom.ObterValidoAsync(codigo);
        if (cupom == null)
            return Json(new { ok = false, aplicado = false, mensagem = "Cupom inválido ou expirado." });

        var (total, _, desconto) = CalcularDescontoCarrinho(itens, cupom);
        if (desconto <= 0)
            return Json(new { ok = false, aplicado = false,
                mensagem = "Este cupom não vale para o(s) curso(s) do seu carrinho." });

        _carrinho.AplicarCupom(cupom.Codigo);
        var escopo = cupom.CursoOnlineId == null ? "qualquer curso" : "curso específico";
        return Json(new
        {
            ok = true,
            aplicado = true,
            codigo = cupom.Codigo,
            pct = cupom.DescontoPercentual,
            escopo,
            mensagem = $"Cupom {cupom.Codigo} aplicado: {cupom.DescontoPercentual}% de desconto.",
            totalOriginal = original,
            total,
            desconto,
            totalOriginalFormatado = original.ToString("C", pt),
            totalFormatado = total.ToString("C", pt),
            descontoFormatado = desconto.ToString("C", pt),
            pixFormatado = (total * 0.9m).ToString("C", pt),
            parcelaFormatada = (total / 10m).ToString("C", pt)
        });
    }

    /// <summary>
    /// Pré-visualiza o desconto de um cupom sobre o TDS Pass (só o cupom global
    /// vale). Não guarda nada: a assinatura revalida no POST pelo campo oculto.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> AplicarCupomPass(string? codigo)
    {
        var pt = new System.Globalization.CultureInfo("pt-BR");
        var plano = await PlanoAtivoAsync();
        if (plano == null) return Json(new { ok = false, mensagem = "Plano indisponível." });

        // Resposta com os valores de um dado preço (usada tanto no preço cheio quanto no com desconto).
        object Resposta(bool ok, bool aplicado, decimal preco, string? cod, int? pct, string mensagem) => new
        {
            ok,
            aplicado,
            codigo = cod,
            pct,
            mensagem,
            total = preco,
            totalFormatado = preco.ToString("C0", pt),
            mensalFormatado = (preco / 10m).ToString("C0", pt),
            parcelaFormatada = (preco / 10m).ToString("C", pt),
            pixFormatado = (preco * 0.9m).ToString("C0", pt)
        };

        if (string.IsNullOrWhiteSpace(codigo))
            return Json(Resposta(true, false, plano.Preco, null, null, ""));

        var cupom = await _cupom.ObterValidoAsync(codigo);
        if (cupom == null || !cupom.AplicaAoPass())
            return Json(Resposta(false, false, plano.Preco, null, null,
                "Cupom inválido para a assinatura (use um cupom geral)."));

        var total = CupomService.PrecoComDesconto(plano.Preco, cupom.DescontoPercentual ?? 0);
        return Json(Resposta(true, true, total, cupom.Codigo, cupom.DescontoPercentual,
            $"Cupom {cupom.Codigo} aplicado: {cupom.DescontoPercentual}% de desconto."));
    }

    /// <summary>
    /// Calcula o total do carrinho com o cupom aplicado item a item (cupom por
    /// curso incide só no curso alvo; global incide em tudo). Retorna o total
    /// com desconto, o total cheio e o valor descontado.
    /// </summary>
    private static (decimal total, decimal original, decimal desconto) CalcularDescontoCarrinho(
        List<ItemCarrinho> itens, Voucher? cupom)
    {
        var original = itens.Sum(i => i.Preco);
        if (cupom == null || !cupom.EhDesconto) return (original, original, 0m);

        var pct = cupom.DescontoPercentual ?? 0;
        var total = itens.Sum(i => cupom.AplicaAoCurso(i.CursoOnlineId)
            ? CupomService.PrecoComDesconto(i.Preco, pct)
            : i.Preco);
        return (total, original, original - total);
    }

    /// <summary>
    /// Lê o cupom guardado na sessão e o valida contra o carrinho atual. Se não
    /// existe, expirou ou não aplica a nenhum item, remove-o da sessão e devolve
    /// sem desconto. Usado no GET e no POST do checkout (fonte única da verdade).
    /// </summary>
    private async Task<(Voucher? cupom, decimal total, decimal original, decimal desconto)> ResolverCupomCarrinhoAsync(
        List<ItemCarrinho> itens)
    {
        var original = itens.Sum(i => i.Preco);
        var codigo = _carrinho.CupomCodigo();
        if (string.IsNullOrEmpty(codigo)) return (null, original, original, 0m);

        var cupom = await _cupom.ObterValidoAsync(codigo);
        if (cupom != null)
        {
            var (total, _, desconto) = CalcularDescontoCarrinho(itens, cupom);
            if (desconto > 0) return (cupom, total, original, desconto);
        }

        _carrinho.AplicarCupom(null); // cupom guardado deixou de valer → descarta
        return (null, original, original, 0m);
    }

    /// <summary>
    /// "Comprar agora" a partir de um hotsite: adiciona o curso (pelo slug) ao
    /// carrinho e leva direto ao checkout. É GET para servir como link simples.
    /// </summary>
    [HttpGet("/comprar/{slug}")]
    public async Task<IActionResult> ComprarAgora(string slug)
    {
        var curso = await _db.CursosOnline
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Slug == slug && c.AVenda && c.Status == StatusCursoOnline.Publicado);
        if (curso != null)
        {
            // "Comprar agora" é compra DIRETA de 1 curso: zera o carrinho antes de
            // adicionar, para não somar com o que o cliente já tinha na sacola
            // (corrige o bug "Power BI + Python = R$ 1.980"). O botão "Adicionar"
            // da vitrine continua sendo um carrinho multi-item normal.
            _carrinho.Limpar();
            await _carrinho.AdicionarAsync(curso.Id);
            // Leva o slug do curso na URL do checkout para o GTM/GA identificar
            // (Page Path), além do evento begin_checkout no dataLayer da página.
            return Redirect($"/Loja/Checkout?curso={Uri.EscapeDataString(slug)}");
        }
        return Redirect("/#features"); // curso inexistente ou fora de venda
    }

    // ── TDS Pass (assinatura) ──────────────────────────────────────────────
    /// <summary>Página de assinatura do TDS Pass (checkout dedicado, fora do carrinho de cursos).</summary>
    [HttpGet("/assinar")]
    public async Task<IActionResult> Assinar()
    {
        var plano = await PlanoAtivoAsync();
        if (plano == null) return Redirect("/#features");

        var vm = new AssinarViewModel { Plano = plano };
        // Pré-preenche se for um ALUNO logado (nunca a sessão de admin).
        var alunoAuth = await HttpContext.AuthenticateAsync(AlunoAuth.Scheme);
        if (alunoAuth.Succeeded && alunoAuth.Principal != null)
        {
            vm.Email = alunoAuth.Principal.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
            vm.Nome = alunoAuth.Principal.FindFirstValue(ClaimTypes.Name) ?? string.Empty;
        }
        return View(vm);
    }

    [HttpPost("/assinar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Assinar(AssinarViewModel model)
    {
        var plano = await PlanoAtivoAsync();
        if (plano == null) return Redirect("/#features");
        model.Plano = plano;

        if (!ModelState.IsValid) return View(model);

        // Cupom (opcional): só o cupom GLOBAL vale para o Pass. Revalida no servidor.
        var cupom = await _cupom.ObterValidoAsync(model.Cupom);
        if (cupom != null && !cupom.AplicaAoPass()) cupom = null;
        var precoFinal = cupom != null
            ? CupomService.PrecoComDesconto(plano.Preco, cupom.DescontoPercentual ?? 0)
            : plano.Preco;
        var descontoPass = plano.Preco - precoFinal;

        // Pedido de assinatura (um item = o plano). Reaproveita o fluxo InfinitePay.
        var pedido = new Pedido
        {
            NomeCliente = model.Nome.Trim(),
            EmailCliente = model.Email.Trim().ToLowerInvariant(),
            TelefoneCliente = model.Telefone?.Trim(),
            Total = precoFinal,
            VoucherId = cupom?.Id,
            CupomCodigo = cupom?.Codigo,
            DescontoValor = descontoPass > 0 ? descontoPass : null,
            Status = StatusPedido.Pendente,
            Itens = new List<PedidoItem>
            {
                new() { PlanoAssinaturaId = plano.Id, Descricao = $"{plano.Nome} — acesso anual a todos os cursos", Preco = precoFinal }
            }
        };
        CapturarDadosRastreamento(pedido);
        _db.Pedidos.Add(pedido);
        await _db.SaveChangesAsync();
        pedido.OrderNsu = pedido.Id.ToString();

        var redirectUrl = Url.Action(nameof(Retorno), "Loja", new { id = pedido.Id, t = pedido.RetornoToken }, Request.Scheme)!;
        var webhookUrl = Url.Action(nameof(Webhook), "Loja", new { id = pedido.Id }, Request.Scheme)!;

        string? url;
        try
        {
            url = await _infinite.CriarLinkAsync(pedido, redirectUrl, webhookUrl);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "[TDS] Assinar: pagamento não configurado.");
            ViewBag.Erro = "O pagamento online ainda não está disponível. Fale conosco pelo WhatsApp.";
            return View(model);
        }

        if (string.IsNullOrWhiteSpace(url))
        {
            ViewBag.Erro = "Não foi possível iniciar o pagamento agora. Tente novamente em instantes.";
            return View(model);
        }

        pedido.InvoiceSlug = ExtrairSlug(url);
        await _db.SaveChangesAsync();
        return Redirect(url);
    }

    /// <summary>Plano ativo preferindo o slug "tds-pass"; cai para qualquer plano à venda.</summary>
    private async Task<PlanoAssinatura?> PlanoAtivoAsync() =>
        await _db.Planos.AsNoTracking().FirstOrDefaultAsync(p => p.Ativo && p.Slug == "tds-pass")
        ?? await _db.Planos.AsNoTracking().FirstOrDefaultAsync(p => p.Ativo);

    /// <summary>
    /// Remove um curso direto da tela de checkout e volta para ela (útil quando o
    /// cliente tem mais de um curso no carrinho e quer tirar algum). Se esvaziar,
    /// o Checkout redireciona para a vitrine.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult RemoverItem(int id)
    {
        _carrinho.Remover(id);
        return Redirect("/Loja/Checkout");
    }

    /// <summary>Marcador de versão + último Id de pedido (diagnóstico de deploy).</summary>
    [HttpGet]
    public async Task<IActionResult> Ping()
    {
        var ultimoId = await _db.Pedidos.OrderByDescending(p => p.Id).Select(p => (int?)p.Id).FirstOrDefaultAsync();
        return Json(new { ok = true, build = "loja-rastreamento-server-v7", ultimoPedido = ultimoId });
    }

    /// <summary>
    /// Diagnóstico do rastreamento pelo servidor: envia um Purchase de TESTE ao Meta
    /// (com test_event_code) e ao GA4 (endpoint /debug) e devolve as respostas cruas.
    /// Só funciona enquanto houver um código de evento de teste configurado
    /// (META_TEST_EVENT_CODE) e a chave `k` for exatamente esse código — ou seja, só
    /// durante a fase de teste. Removido o código de teste, o endpoint volta a dar 404.
    /// Não envia nada de produção e não marca o pedido.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> DiagRastreamento(string? k)
    {
        var chave = await _conversao.ChaveDiagAsync();
        if (string.IsNullOrWhiteSpace(chave) || k != chave)
            return NotFound();

        var (meta, ga4) = await _conversao.TestarAsync();
        return Json(new { meta, ga4 });
    }

    /// <summary>
    /// Estado da configuração do rastreamento pelo servidor — para confirmar que a
    /// produção está limpa (envio sem test_event_code) antes de uma compra real.
    /// Guardado pela chave de diagnóstico; não expõe segredos.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> DiagStatus(string? k)
    {
        var chave = await _conversao.ChaveDiagAsync();
        if (string.IsNullOrWhiteSpace(chave) || k != chave)
            return NotFound();
        return Json(await _conversao.StatusAsync());
    }

    /// <summary>
    /// Teste da integração do dashboard de vendas (planilha): envia uma linha
    /// "TESTE-DEV" e devolve a resposta crua. Guardado pela chave de diagnóstico.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> TestarPlanilha(string? k)
    {
        var chave = await _conversao.ChaveDiagAsync();
        if (string.IsNullOrWhiteSpace(chave) || k != chave)
            return NotFound();
        return Json(new { resultado = await _conversao.TestarPlanilhaAsync() });
    }

    /// <summary>
    /// Envio retroativo das vendas aprovadas para a planilha, a partir de uma data
    /// (padrão 01/12/2026). O endpoint ignora repetidos. Chave de diagnóstico.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> ReenviarPlanilha(string? k, string? desde)
    {
        var chave = await _conversao.ChaveDiagAsync();
        if (string.IsNullOrWhiteSpace(chave) || k != chave)
            return NotFound();
        if (!DateTime.TryParse(desde, out var dt))
            dt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Unspecified);
        return Json(await _conversao.ReenviarPlanilhaDesdeAsync(dt));
    }

    /// <summary>
    /// Diagnóstico de UM pedido: diz se o envio pelo servidor (Meta/GA4) já saiu,
    /// quantas tentativas, valor/curso e se capturou fbp/fbc/_ga. NÃO expõe dados
    /// pessoais (sem nome, e-mail, telefone). Casa por Id ou NSU; sem id → último
    /// pedido pago. Só funciona enquanto houver código de teste configurado
    /// (fase de teste) — em produção limpa o endpoint some (404).
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> DiagPedido(string? k, string? id)
    {
        var chave = await _conversao.ChaveDiagAsync();
        if (string.IsNullOrWhiteSpace(chave) || k != chave)
            return NotFound();

        Pedido? pedido = null;
        if (int.TryParse(id, out var pid))
            pedido = await _db.Pedidos.Include(p => p.Itens).FirstOrDefaultAsync(p => p.Id == pid);
        if (pedido == null && !string.IsNullOrWhiteSpace(id))
        {
            var alvo = NormalizarNsu(id);
            if (alvo.Length > 0)
            {
                var recentes = await _db.Pedidos.Include(p => p.Itens)
                    .OrderByDescending(p => p.Id).Take(300).ToListAsync();
                pedido = recentes.FirstOrDefault(p => NormalizarNsu(p.OrderNsu) == alvo);
            }
        }
        pedido ??= await _db.Pedidos.Include(p => p.Itens)
            .Where(p => p.Status == StatusPedido.Pago)
            .OrderByDescending(p => p.Id).FirstOrDefaultAsync();
        if (pedido == null)
            return Json(new { ok = false, mensagem = "Nenhum pedido encontrado." });

        return Json(new
        {
            ok = true,
            pedido = pedido.Id,
            status = pedido.Status.ToString(),
            pago = pedido.Status == StatusPedido.Pago,
            pagoEm = pedido.PagoEm,
            total = pedido.Total,
            valorRecebido = pedido.ValorRecebido,
            metodo = pedido.MetodoPagamento,
            metaEnviadoEm = pedido.MetaCapiEnviadoEm,
            ga4EnviadoEm = pedido.Ga4MpEnviadoEm,
            tentativas = pedido.EnvioServerTentativas,
            temFbp = !string.IsNullOrWhiteSpace(pedido.Fbp),
            temFbc = !string.IsNullOrWhiteSpace(pedido.Fbc),
            temGaClientId = !string.IsNullOrWhiteSpace(pedido.GaClientId),
            temGaSessionId = !string.IsNullOrWhiteSpace(pedido.GaSessionId),
            planilhaEnviadoEm = pedido.PlanilhaVendaEnviadoEm,
            utmSource = pedido.UtmSource,
            utmMedium = pedido.UtmMedium,
            utmCampaign = pedido.UtmCampaign,
            itens = pedido.Itens.Count
        });
    }

    private async Task<IActionResult> EstadoJson(bool ok, string? mensagem)
    {
        var itens = await _carrinho.ItensAsync();
        var cultura = new System.Globalization.CultureInfo("pt-BR");
        return Json(new
        {
            ok,
            mensagem,
            quantidade = itens.Count,
            total = itens.Sum(i => i.Preco),
            totalFormatado = itens.Sum(i => i.Preco).ToString("C", cultura),
            itens = itens.Select(i => new
            {
                id = i.CursoOnlineId,
                nome = i.Nome,
                preco = i.Preco,
                precoFormatado = i.Preco.ToString("C", cultura),
                cor = string.IsNullOrWhiteSpace(i.CorCapa) ? "#0d9488" : i.CorCapa,
                icone = string.IsNullOrWhiteSpace(i.IconeCapa) ? "bi-play-circle" : i.IconeCapa
            })
        });
    }

    // ── Checkout ───────────────────────────────────────────────────────────
    [HttpGet]
    public async Task<IActionResult> Checkout()
    {
        var itens = await _carrinho.ItensAsync();
        if (itens.Count == 0)
        {
            TempData["LojaErro"] = "Seu carrinho está vazio.";
            return Redirect("/#features");
        }

        var (cupom, total, original, desconto) = await ResolverCupomCarrinhoAsync(itens);
        var vm = new CheckoutViewModel
        {
            Itens = itens,
            Total = total,
            TotalOriginal = original,
            CupomCodigo = cupom?.Codigo,
            DescontoPercentual = cupom?.DescontoPercentual,
            DescontoValor = desconto
        };
        ViewBag.BeginCheckoutJson = MontarBeginCheckoutJson(itens, total);
        ViewBag.CursoDataLayerJson = MontarCursoDataLayerJson(itens, total);

        // Pré-preenche os dados SOMENTE se for um ALUNO logado (comprando outro
        // curso) — nunca a sessão de admin, para não confundir o comprador.
        var alunoAuth = await HttpContext.AuthenticateAsync(AlunoAuth.Scheme);
        if (alunoAuth.Succeeded && alunoAuth.Principal != null)
        {
            vm.Email = alunoAuth.Principal.FindFirstValue(ClaimTypes.Email) ?? string.Empty;
            vm.Nome = alunoAuth.Principal.FindFirstValue(ClaimTypes.Name) ?? string.Empty;
        }
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Checkout(CheckoutViewModel model)
    {
        var itens = await _carrinho.ItensAsync();
        // Revalida o cupom da sessão contra o carrinho (nunca confia no cliente).
        var (cupom, total, original, desconto) = await ResolverCupomCarrinhoAsync(itens);
        model.Itens = itens;
        model.Total = total;
        model.TotalOriginal = original;
        model.CupomCodigo = cupom?.Codigo;
        model.DescontoPercentual = cupom?.DescontoPercentual;
        model.DescontoValor = desconto;
        ViewBag.BeginCheckoutJson = MontarBeginCheckoutJson(itens, total);
        ViewBag.CursoDataLayerJson = MontarCursoDataLayerJson(itens, total);

        if (itens.Count == 0)
        {
            TempData["LojaErro"] = "Seu carrinho está vazio.";
            return Redirect("/#features");
        }
        if (!ModelState.IsValid) return View(model);

        // Monta e salva o pedido (Pendente). O preço de cada item já leva o desconto
        // do cupom (cupom por curso só abate o curso alvo), e o InfinitePay cobra esse valor.
        var pct = cupom?.DescontoPercentual ?? 0;
        var pedido = new Pedido
        {
            NomeCliente = model.Nome.Trim(),
            EmailCliente = model.Email.Trim().ToLowerInvariant(),
            TelefoneCliente = model.Telefone?.Trim(),
            Total = total,
            VoucherId = cupom?.Id,
            CupomCodigo = cupom?.Codigo,
            DescontoValor = desconto > 0 ? desconto : null,
            Status = StatusPedido.Pendente,
            Itens = itens.Select(i => new PedidoItem
            {
                CursoOnlineId = i.CursoOnlineId,
                Descricao = i.Nome,
                Preco = cupom != null && cupom.AplicaAoCurso(i.CursoOnlineId)
                    ? CupomService.PrecoComDesconto(i.Preco, pct)
                    : i.Preco
            }).ToList()
        };
        CapturarDadosRastreamento(pedido);
        _db.Pedidos.Add(pedido);
        await _db.SaveChangesAsync();

        pedido.OrderNsu = pedido.Id.ToString();

        // O Id do pedido vai na PRÓPRIA URL de retorno/webhook (que nós controlamos):
        // /Loja/Retorno/{id} e /Loja/Webhook/{id}. A InfinitePay chama essas URLs com
        // o nosso Id intacto — ela gera o próprio order_nsu e um slug de fatura
        // diferente do slug do link, então esses não serviam para casar o pedido.
        var redirectUrl = Url.Action(nameof(Retorno), "Loja", new { id = pedido.Id, t = pedido.RetornoToken }, Request.Scheme)!;
        var webhookUrl = Url.Action(nameof(Webhook), "Loja", new { id = pedido.Id }, Request.Scheme)!;

        string? url;
        try
        {
            url = await _infinite.CriarLinkAsync(pedido, redirectUrl, webhookUrl);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "[TDS] Checkout: pagamento não configurado.");
            ViewBag.Erro = "O pagamento online ainda não está disponível. Fale conosco pelo WhatsApp.";
            return View(model);
        }

        if (string.IsNullOrWhiteSpace(url))
        {
            ViewBag.Erro = "Não foi possível iniciar o pagamento agora. Tente novamente em instantes.";
            return View(model);
        }

        // Guarda o slug da fatura (último segmento da URL do checkout) — é o
        // identificador mais confiável para casar o pedido no retorno/webhook.
        pedido.InvoiceSlug = ExtrairSlug(url);
        await _db.SaveChangesAsync();

        _carrinho.Limpar();
        return Redirect(url);
    }

    // ── Retorno do cliente (redirect_url do InfinitePay) ───────────────────
    [HttpGet]
    public async Task<IActionResult> Retorno(int? id, string? t, string? order_nsu, string? slug, string? transaction_nsu)
    {
        // Prioriza o Id que nós colocamos na URL; cai para order_nsu/slug por garantia.
        var pedido = (id.HasValue
                ? await _db.Pedidos.Include(p => p.Itens).FirstOrDefaultAsync(p => p.Id == id.Value)
                : null)
            ?? await LocalizarPedidoAsync(order_nsu, slug);

        if (pedido == null)
        {
            ViewBag.Estado = "erro";
            return View();
        }

        // Esta página só revela os dados do pedido (e-mail do comprador) para quem chega
        // com o token imprevisível do redirect. Sem ele, mostra uma página neutra — assim
        // ninguém varre Ids sequenciais na URL para ver e-mails de outros clientes.
        var tokenOk = !string.IsNullOrEmpty(t) && t == pedido.RetornoToken;

        if (pedido.Status != StatusPedido.Pago)
        {
            // Fallback: confere direto na InfinitePay (caso o webhook ainda não tenha chegado).
            // O "paid" é a autoridade; o valor recebido vem líquido da taxa, não exigimos o cheio.
            var v = await _infinite.VerificarAsync(pedido.OrderNsu, transaction_nsu, slug);
            if (v.Pago)
                await ConfirmarPedidoAsync(pedido, transaction_nsu, slug, v.MetodoPagamento, v.ValorCentavos);
        }

        ViewBag.Estado = pedido.Status == StatusPedido.Pago ? "pago" : "processando";

        if (!tokenOk)
        {
            // Visitante sem token válido: página neutra, sem e-mail e sem evento de compra.
            ViewBag.SemToken = true;
            return View(pedido);
        }

        // Retry oportunista do envio pelo servidor (se o webhook/tentativa anterior falhou).
        if (pedido.Status == StatusPedido.Pago && (pedido.MetaCapiEnviadoEm == null || pedido.Ga4MpEnviadoEm == null))
            await _conversao.TentarEnviarAsync(pedido);

        ViewBag.Email = pedido.EmailCliente;
        // Só expõe o evento "purchase" quando o pagamento está aprovado; a view
        // dispara 1x por pedido (dedup no sessionStorage), pois o estado
        // "processando" recarrega e pode reentrar em "pago".
        if (pedido.Status == StatusPedido.Pago)
            ViewBag.PurchaseJson = await MontarPurchaseJsonAsync(pedido);
        return View(pedido);
    }

    // ── Webhook de pagamento aprovado (InfinitePay → nós) ──────────────────
    [HttpPost]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Webhook(int? id)
    {
        string body;
        using (var reader = new StreamReader(Request.Body))
            body = await reader.ReadToEndAsync();

        string? orderNsu = null, transactionNsu = null, slug = null, metodo = null;
        long valorCentavos = 0;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.TryGetProperty("order_nsu", out var o)) orderNsu = o.GetString();
            if (root.TryGetProperty("transaction_nsu", out var t)) transactionNsu = t.GetString();
            if (root.TryGetProperty("invoice_slug", out var s)) slug = s.GetString();
            if (root.TryGetProperty("capture_method", out var cm)) metodo = cm.GetString();
            // Valor pago: prioriza paid_amount, cai para amount.
            if (root.TryGetProperty("paid_amount", out var pa) && pa.TryGetInt64(out var v1)) valorCentavos = v1;
            else if (root.TryGetProperty("amount", out var am) && am.TryGetInt64(out var v2)) valorCentavos = v2;
        }
        catch
        {
            _logger.LogWarning("[TDS] Webhook InfinitePay com corpo inválido: {Body}", body);
            return Ok(); // não pedir reenvio de algo que não dá para processar
        }

        // Prioriza o Id que nós colocamos na URL do webhook; cai para order_nsu/slug.
        var pedido = (id.HasValue
                ? await _db.Pedidos.Include(p => p.Itens).FirstOrDefaultAsync(p => p.Id == id.Value)
                : null)
            ?? await LocalizarPedidoAsync(orderNsu, slug);
        if (pedido == null || pedido.Status == StatusPedido.Pago) return Ok(); // desconhecido ou já processado

        // O webhook só é enviado quando o pagamento é aprovado, e casamos o pedido pelo
        // nosso próprio Id na URL. ATENÇÃO: no Pix o valor avisado vem com o DESCONTO do
        // Pix já aplicado (não é taxa da operadora), então é NORMAL ser menor que o total
        // cobrado — NÃO exigimos o valor cheio. Aceitamos um valor compatível (acima da
        // metade do total, folga mais que suficiente para o desconto); se vier
        // ausente/baixo demais, confirmamos pela conferência oficial (payment_check,
        // cujo "paid" é a autoridade).
        var minimoAceitavel = (long)decimal.Round(pedido.TotalCentavos * 0.5m);
        if (valorCentavos > 0 && valorCentavos >= minimoAceitavel)
        {
            await ConfirmarPedidoAsync(pedido, transactionNsu, slug, metodo, valorCentavos);
        }
        else
        {
            var v = await _infinite.VerificarAsync(pedido.OrderNsu, transactionNsu, slug);
            if (v.Pago)
                await ConfirmarPedidoAsync(pedido, transactionNsu, slug, v.MetodoPagamento ?? metodo,
                    v.ValorCentavos > 0 ? v.ValorCentavos : valorCentavos);
            else
                _logger.LogWarning("[TDS] Webhook: pagamento não confirmado para pedido {Id} (recebido {Cent}c, total {Total}c, slug {Slug}).",
                    pedido.Id, valorCentavos, pedido.TotalCentavos, slug);
        }

        return Ok();
    }

    /// <summary>
    /// Monta o JSON do evento GA4 "begin_checkout" para o dataLayer, com os cursos
    /// que estão indo para o checkout (item_id/slug, nome, preço e link do curso).
    /// É isso que o Google Tag Manager lê para saber quais cursos entraram no checkout.
    /// </summary>
    private string MontarBeginCheckoutJson(List<ItemCarrinho> itens, decimal? totalOverride = null)
    {
        var req = HttpContext.Request;
        var baseUrl = $"{req.Scheme}://{req.Host}";
        var payload = new
        {
            @event = "begin_checkout",
            ecommerce = new
            {
                currency = "BRL",
                value = totalOverride ?? itens.Sum(i => i.Preco),
                items = itens.Select(i => new
                {
                    item_id = string.IsNullOrWhiteSpace(i.Slug) ? i.CursoOnlineId.ToString() : i.Slug,
                    item_name = i.Nome,
                    price = i.Preco,
                    quantity = 1,
                    item_url = string.IsNullOrWhiteSpace(i.Slug) ? null : $"{baseUrl}/curso/{i.Slug}/"
                }).ToList()
            }
        };
        return System.Text.Json.JsonSerializer.Serialize(payload);
    }

    /// <summary>
    /// Monta o JSON com os dados do curso para o dataLayer da página de checkout,
    /// no formato combinado com o Tag Manager (curso_slug / curso_nome / curso_valor
    /// / curso_valor_pix / curso_moeda). Carrinho de 1 item → aquele curso; vários
    /// itens → total somado com slug genérico "multiplos".
    /// </summary>
    private string MontarCursoDataLayerJson(List<ItemCarrinho> itens, decimal? totalOverride = null)
    {
        var total = totalOverride ?? itens.Sum(i => i.Preco);
        string slug, nome;
        if (itens.Count == 1)
        {
            slug = string.IsNullOrWhiteSpace(itens[0].Slug) ? itens[0].CursoOnlineId.ToString() : itens[0].Slug!;
            nome = itens[0].Nome;
        }
        else
        {
            slug = "multiplos";
            nome = $"{itens.Count} cursos";
        }
        var payload = new
        {
            curso_slug = slug,
            curso_nome = nome,
            curso_valor = total,
            curso_valor_pix = decimal.Round(total * 0.9m, 2),
            curso_moeda = "BRL"
        };
        return System.Text.Json.JsonSerializer.Serialize(payload);
    }

    /// <summary>
    /// Monta o JSON do evento GA4 "purchase" para o dataLayer da página de confirmação,
    /// no formato combinado com o Tag Manager. O valor é o realmente recebido (no Pix já
    /// vem com o desconto; senão, o total). payment_type é normalizado para pix/cartao/boleto.
    /// </summary>
    private async Task<string> MontarPurchaseJsonAsync(Pedido pedido)
    {
        var item = pedido.Itens.FirstOrDefault();
        string slug = string.Empty, nome = string.Empty;
        if (pedido.Itens.Count > 1)
        {
            slug = "multiplos";
            nome = $"{pedido.Itens.Count} itens";
        }
        else if (item != null)
        {
            if (item.PlanoAssinaturaId.HasValue)
            {
                slug = "tds-pass";
                nome = "TDS Pass";
            }
            else if (item.CursoOnlineId.HasValue)
            {
                var c = await _db.CursosOnline.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == item.CursoOnlineId.Value);
                slug = c?.Slug ?? item.CursoOnlineId.Value.ToString();
                nome = c?.Nome ?? item.Descricao ?? string.Empty;
            }
        }

        var payload = new
        {
            @event = "purchase",
            transaction_id = pedido.OrderNsu,
            // Valor realmente cobrado; nunca acima do total (defensivo contra o "1.8").
            value = Math.Min(pedido.ValorRecebido ?? pedido.Total, pedido.Total),
            currency = "BRL",
            payment_type = MapearMetodoPagamento(pedido.MetodoPagamento),
            curso_slug = slug,
            curso_nome = nome
        };
        return System.Text.Json.JsonSerializer.Serialize(payload);
    }

    /// <summary>Normaliza o método (código da InfinitePay) para pix / cartao / boleto.</summary>
    private static string MapearMetodoPagamento(string? metodo)
    {
        if (string.IsNullOrWhiteSpace(metodo)) return string.Empty;
        var m = metodo.ToLowerInvariant();
        if (m.Contains("pix")) return "pix";
        if (m.Contains("boleto")) return "boleto";
        if (m.Contains("credit") || m.Contains("card") || m.Contains("cart")) return "cartao";
        return m;
    }

    /// <summary>Localiza o pedido por order_nsu ou, se não achar, pelo slug da fatura.</summary>
    private async Task<Pedido?> LocalizarPedidoAsync(string? orderNsu, string? slug)
    {
        Pedido? pedido = null;
        if (!string.IsNullOrWhiteSpace(orderNsu))
        {
            // 1) match direto
            pedido = await _db.Pedidos.Include(p => p.Itens).FirstOrDefaultAsync(p => p.OrderNsu == orderNsu);

            // 2) order_nsu numérico == Id do pedido
            if (pedido == null && int.TryParse(orderNsu, out var pid))
                pedido = await _db.Pedidos.Include(p => p.Itens).FirstOrDefaultAsync(p => p.Id == pid);

            // 3) GUID devolvido pela InfinitePay em outro formato (com hífens/caixa
            //    diferente). Compara ignorando tudo que não for letra/dígito.
            if (pedido == null)
            {
                var alvo = NormalizarNsu(orderNsu);
                if (alvo.Length > 0)
                {
                    var recentes = await _db.Pedidos.Include(p => p.Itens)
                        .OrderByDescending(p => p.Id).Take(300).ToListAsync();
                    pedido = recentes.FirstOrDefault(p => NormalizarNsu(p.OrderNsu) == alvo);
                }
            }
        }

        // 4) pelo slug da fatura
        if (pedido == null && !string.IsNullOrWhiteSpace(slug))
            pedido = await _db.Pedidos.Include(p => p.Itens).FirstOrDefaultAsync(p => p.InvoiceSlug == slug);

        return pedido;
    }

    /// <summary>Normaliza o NSU para comparação (só letras/dígitos, minúsculo) —
    /// a InfinitePay pode devolver o mesmo GUID com hífens ou caixa diferente.</summary>
    private static string NormalizarNsu(string? s) =>
        new string((s ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    /// <summary>Extrai o slug (último segmento) da URL do checkout do InfinitePay.</summary>
    private static string? ExtrairSlug(string url)
    {
        try
        {
            var segs = new Uri(url).Segments;
            return segs.Length > 0 ? segs[^1].Trim('/') : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// Captura, no momento do checkout, os dados que o Meta/GA4 precisam para casar a
    /// compra com a visita (cookies _fbp/_fbc/_ga, IP, user agent, URL de origem).
    /// Guardados no pedido para o envio pelo servidor quando o pagamento é aprovado.
    /// </summary>
    private void CapturarDadosRastreamento(Pedido pedido)
    {
        var req = HttpContext.Request;

        pedido.Fbp = req.Cookies.TryGetValue("_fbp", out var fbp) ? Limitar(fbp, 120) : null;

        // _fbc, em ordem de preferência:
        //  1) cookie _fbc (o que o Pixel gravou — casa com o evento do navegador);
        //  2) fbclid na URL do checkout (raro, mas se vier, monta na hora);
        //  3) tds_fbc de primeiro toque (fbclid da página de entrada, 90d) — cobre o
        //     caso comum em que o Pixel não gravou o _fbc e o fbclid não chega aqui.
        if (req.Cookies.TryGetValue("_fbc", out var fbc) && !string.IsNullOrWhiteSpace(fbc))
            pedido.Fbc = Limitar(fbc, 200);
        else if (req.Query.TryGetValue("fbclid", out var fbclid) && !string.IsNullOrWhiteSpace(fbclid))
            pedido.Fbc = Limitar($"fb.1.{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}.{fbclid}", 200);
        else if (req.Cookies.TryGetValue("tds_fbc", out var fbcFt) && !string.IsNullOrWhiteSpace(fbcFt))
            pedido.Fbc = Limitar(fbcFt, 200);

        // _ga = "GA1.1.1234567890.1700000000" → client_id = "1234567890.1700000000".
        if (req.Cookies.TryGetValue("_ga", out var ga) && !string.IsNullOrWhiteSpace(ga))
        {
            var partes = ga.Split('.');
            if (partes.Length >= 4) pedido.GaClientId = $"{partes[^2]}.{partes[^1]}";
        }

        // _ga_8CSWJ5JRJE = cookie de SESSÃO do GA4. session_id é o 1º campo de dados:
        //   formato antigo  "GS1.1.<session_id>.<...>"      → partes[2] já é o id
        //   formato atual    "GS2.1.s<session_id>$o1$g1$..." → tira o "s" e corta no "$"
        if (req.Cookies.TryGetValue("_ga_8CSWJ5JRJE", out var gaSes) && !string.IsNullOrWhiteSpace(gaSes))
        {
            var partes = gaSes.Split('.');
            if (partes.Length >= 3)
            {
                var token = partes[2];
                if (token.StartsWith('s') || token.StartsWith('S')) token = token[1..];
                var cifrao = token.IndexOf('$');
                if (cifrao >= 0) token = token[..cifrao];
                token = new string(token.TakeWhile(char.IsDigit).ToArray());
                if (token.Length > 0) pedido.GaSessionId = token;
            }
        }

        // IP real: atrás do proxy do Azure vem no X-Forwarded-For (1º da lista).
        string? ip = null;
        if (req.Headers.TryGetValue("X-Forwarded-For", out var xff) && xff.Count > 0)
            ip = xff.ToString().Split(',')[0].Trim();
        if (string.IsNullOrWhiteSpace(ip))
            ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        pedido.ClienteIp = Limitar(ip, 60);

        pedido.ClienteUserAgent = Limitar(req.Headers.UserAgent.ToString(), 400);
        pedido.OrigemUrl = Limitar(req.Headers.Referer.ToString(), 400);

        CapturarUtm(pedido);
    }

    /// <summary>
    /// Grava no pedido os utm_* de primeiro toque: o cookie tds_utm (1ª entrada, 30d)
    /// tem precedência; na falta dele, usa os utm_* da query atual. Sem UTM: fica vazio.
    /// </summary>
    private void CapturarUtm(Pedido pedido)
    {
        var req = HttpContext.Request;
        Dictionary<string, string>? doCookie = null;
        if (req.Cookies.TryGetValue("tds_utm", out var raw) && !string.IsNullOrWhiteSpace(raw))
        {
            try { doCookie = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(raw); }
            catch { /* cookie corrompido: ignora */ }
        }
        string? Valor(string chave)
        {
            if (doCookie != null && doCookie.TryGetValue(chave, out var v) && !string.IsNullOrWhiteSpace(v)) return v;
            if (req.Query.TryGetValue(chave, out var q) && !string.IsNullOrWhiteSpace(q)) return q.ToString();
            return null;
        }
        pedido.UtmSource = Limitar(Valor("utm_source"), 100);
        pedido.UtmMedium = Limitar(Valor("utm_medium"), 100);
        pedido.UtmCampaign = Limitar(Valor("utm_campaign"), 150);
        pedido.UtmContent = Limitar(Valor("utm_content"), 150);
        pedido.UtmTerm = Limitar(Valor("utm_term"), 150);
    }

    private static string? Limitar(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var v = valor.Trim();
        return v.Length <= max ? v : v[..max];
    }

    /// <summary>Marca o pedido como pago e libera o acesso (idempotente).</summary>
    private async Task ConfirmarPedidoAsync(Pedido pedido, string? transactionNsu, string? slug, string? metodo, long valorRecebidoCentavos = 0)
    {
        if (pedido.Status == StatusPedido.Pago) return;

        pedido.Status = StatusPedido.Pago;
        pedido.PagoEm = DateTime.Now;
        pedido.TransactionNsu = transactionNsu;
        if (!string.IsNullOrWhiteSpace(slug)) pedido.InvoiceSlug = slug;
        pedido.MetodoPagamento = metodo;
        // Guarda o valor informado pela InfinitePay (no Pix, já com o desconto do Pix aplicado).
        if (valorRecebidoCentavos > 0) pedido.ValorRecebido = valorRecebidoCentavos / 100m;
        // Diagnóstico: o recebido jamais deveria passar do total cobrado. Se passar,
        // registra para investigar (foi a origem do "value 1.8" relatado pelo consultor).
        if (pedido.ValorRecebido.HasValue && pedido.ValorRecebido.Value > pedido.Total)
            _logger.LogWarning("[TDS] Pedido {Id}: ValorRecebido {Rec} maior que Total {Tot} (centavos informados: {Cent}).",
                pedido.Id, pedido.ValorRecebido, pedido.Total, valorRecebidoCentavos);

        // Conta o uso do cupom de desconto só agora (pagamento aprovado), não no
        // checkout — assim um checkout abandonado não gasta usos. Idempotente: este
        // método só roda uma vez por pedido (guard de Status==Pago no topo).
        if (pedido.VoucherId.HasValue)
        {
            var voucher = await _db.Vouchers.FirstOrDefaultAsync(v => v.Id == pedido.VoucherId.Value);
            if (voucher != null) voucher.UsosFeitos += 1;
        }

        await _db.SaveChangesAsync();

        // Cursos avulsos no pedido → matrícula vitalícia.
        var cursoIds = pedido.Itens.Where(i => i.CursoOnlineId.HasValue).Select(i => i.CursoOnlineId!.Value).ToList();
        // Promoção "compre um, ganhe outro" (appsettings: PromocaoBonus).
        cursoIds = await PromocaoBonus.ComBonusAsync(_db, _config, pedido.CriadoEm, cursoIds, _logger, pedido.OrderNsu);
        if (cursoIds.Count > 0)
            await _matricula.ProvisionarAsync(pedido.NomeCliente, pedido.EmailCliente, pedido.TelefoneCliente, cursoIds);

        // Planos de assinatura (TDS Pass) no pedido → cria/ativa a assinatura.
        var planoIds = pedido.Itens.Where(i => i.PlanoAssinaturaId.HasValue).Select(i => i.PlanoAssinaturaId!.Value).Distinct().ToList();
        foreach (var planoId in planoIds)
        {
            var plano = await _db.Planos.FirstOrDefaultAsync(p => p.Id == planoId);
            if (plano != null)
                await _matricula.ProvisionarAssinaturaAsync(pedido.NomeCliente, pedido.EmailCliente, pedido.TelefoneCliente, plano, pedido.Id);
        }

        _logger.LogInformation("[TDS] Pedido {Nsu} pago e acesso liberado para {Email}.", pedido.OrderNsu, pedido.EmailCliente);

        // Aviso de nova compra para a TDS (não falha a confirmação se o e-mail não sair).
        try { await _email.EnviarAvisoCompraAsync(pedido); }
        catch (Exception ex) { _logger.LogError(ex, "[TDS] Falha ao enviar aviso de compra do pedido {Id}.", pedido.Id); }

        // Envia a compra pelo servidor (Meta CAPI + GA4 MP). Nunca trava a liberação
        // do acesso — o serviço engole falhas e o retry é feito depois (Retorno GET).
        try { await _conversao.TentarEnviarAsync(pedido); }
        catch (Exception ex) { _logger.LogError(ex, "[TDS] Falha ao enviar conversão do pedido {Id}.", pedido.Id); }
    }
}
