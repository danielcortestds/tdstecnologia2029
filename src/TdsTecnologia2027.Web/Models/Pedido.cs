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
