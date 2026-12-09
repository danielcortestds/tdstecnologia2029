using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TdsTecnologia2027.Web.Models;

/// <summary>Situação de um pedido da loja.</summary>
public enum StatusPedido
{
    Pendente = 0,
    Pago = 1,
    Cancelado = 2
}

/// <summary>
/// Pedido de compra de cursos online. Gerado no checkout (Pendente) e confirmado
/// pelo webhook/retorno do InfinitePay (Pago), quando o acesso é liberado.
/// </summary>
public class Pedido
{
    public int Id { get; set; }

    /// <summary>Identificador enviado ao InfinitePay (order_nsu). Único.</summary>
    [Required]
    [StringLength(60)]
    public string OrderNsu { get; set; } = Guid.NewGuid().ToString("N");

    [Required]
    [StringLength(150)]
    [Display(Name = "Nome")]
    public string NomeCliente { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [StringLength(150)]
    [Display(Name = "E-mail")]
    public string EmailCliente { get; set; } = string.Empty;

    [StringLength(40)]
    [Display(Name = "Telefone")]
    public string? TelefoneCliente { get; set; }

    [Column(TypeName = "decimal(10,2)")]
    public decimal Total { get; set; }

    /// <summary>
    /// Valor que a InfinitePay informou como recebido. No Pix fica abaixo do
    /// <see cref="Total"/> cobrado — a diferença é o DESCONTO do Pix (só vale no Pix;
    /// não é taxa da operadora de crédito). Null enquanto o pagamento não foi confirmado.
    /// </summary>
    [Column(TypeName = "decimal(10,2)")]
    public decimal? ValorRecebido { get; set; }

    /// <summary>Cupom de desconto aplicado (null = sem cupom). Para auditoria/relatório.</summary>
    public int? VoucherId { get; set; }
    public Voucher? Voucher { get; set; }

    /// <summary>Snapshot do código do cupom usado (ex.: "PROMO20"), se houve.</summary>
    [StringLength(30)]
    public string? CupomCodigo { get; set; }

    /// <summary>Valor descontado pelo cupom (diferença entre preço cheio e cobrado).</summary>
    [Column(TypeName = "decimal(10,2)")]
    public decimal? DescontoValor { get; set; }

    public StatusPedido Status { get; set; } = StatusPedido.Pendente;

    /// <summary>Código da fatura no InfinitePay (invoice_slug).</summary>
    [StringLength(80)]
    public string? InvoiceSlug { get; set; }

    [StringLength(80)]
    public string? TransactionNsu { get; set; }

    [StringLength(30)]
    public string? MetodoPagamento { get; set; }

    public DateTime CriadoEm { get; set; } = DateTime.Now;
    public DateTime? PagoEm { get; set; }

    /// <summary>
    /// Token imprevisível para a página de retorno do cliente (/Loja/Retorno). Evita
    /// que, trocando o Id sequencial na URL, alguém veja o e-mail de outro comprador.
    /// </summary>
    [StringLength(40)]
    public string RetornoToken { get; set; } = Guid.NewGuid().ToString("N");

    // ── Dados para o rastreamento pelo servidor (Meta CAPI / GA4 MP) ────────
    // Capturados no checkout; usados ao confirmar o pagamento.
    [StringLength(120)] public string? Fbp { get; set; }
    [StringLength(200)] public string? Fbc { get; set; }
    [StringLength(80)] public string? GaClientId { get; set; }
    /// <summary>
    /// ID da sessão GA4 (do cookie _ga_8CSWJ5JRJE). Enviado como session_id no MP
    /// para a compra ser atribuída à mesma sessão/origem de campanha do navegador.
    /// </summary>
    [StringLength(40)] public string? GaSessionId { get; set; }
    [StringLength(60)] public string? ClienteIp { get; set; }
    [StringLength(400)] public string? ClienteUserAgent { get; set; }
    [StringLength(400)] public string? OrigemUrl { get; set; }

    // ── UTM de primeiro toque (campanha de origem) ─────────────────────────
    // Gravados no checkout a partir do cookie tds_utm (1ª página de entrada) ou,
    // na falta dele, da query atual. Enviados ao dashboard de vendas (planilha).
    [StringLength(100)] public string? UtmSource { get; set; }
    [StringLength(100)] public string? UtmMedium { get; set; }
    [StringLength(150)] public string? UtmCampaign { get; set; }
    [StringLength(150)] public string? UtmContent { get; set; }
    [StringLength(150)] public string? UtmTerm { get; set; }

    /// <summary>Quando a compra foi enviada ao Meta (null = ainda não).</summary>
    public DateTime? MetaCapiEnviadoEm { get; set; }
    /// <summary>Quando a compra foi enviada ao GA4 (null = ainda não).</summary>
    public DateTime? Ga4MpEnviadoEm { get; set; }
    /// <summary>Quando a venda foi registrada na planilha Google (null = ainda não).</summary>
    public DateTime? PlanilhaVendaEnviadoEm { get; set; }
    /// <summary>Tentativas de envio pelo servidor (limite de 3).</summary>
    public int EnvioServerTentativas { get; set; }

    public ICollection<PedidoItem> Itens { get; set; } = new List<PedidoItem>();

    public long TotalCentavos => (long)decimal.Round(Total * 100m, 0);
}

/// <summary>Item (curso) dentro de um pedido. Guarda nome e preço no momento da compra.</summary>
public class PedidoItem
{
    public int Id { get; set; }

    public int PedidoId { get; set; }
    public Pedido? Pedido { get; set; }

    /// <summary>Curso do item (null quando o item é um plano de assinatura).</summary>
    public int? CursoOnlineId { get; set; }
    public CursoOnline? CursoOnline { get; set; }

    /// <summary>Plano de assinatura do item (null quando o item é um curso).</summary>
    public int? PlanoAssinaturaId { get; set; }
    public PlanoAssinatura? PlanoAssinatura { get; set; }

    [Required]
    [StringLength(160)]
    public string Descricao { get; set; } = string.Empty;

    [Column(TypeName = "decimal(10,2)")]
    public decimal Preco { get; set; }
}
