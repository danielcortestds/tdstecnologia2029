using System.ComponentModel.DataAnnotations;
using TdsTecnologia2027.Web.Services;

namespace TdsTecnologia2027.Web.Models;

public class CheckoutViewModel
{
    [Required(ErrorMessage = "Informe seu nome.")]
    [StringLength(150)]
    [Display(Name = "Nome completo")]
    public string Nome { get; set; } = string.Empty;

    [Required(ErrorMessage = "Informe seu e-mail.")]
    [EmailAddress(ErrorMessage = "E-mail inválido.")]
    [StringLength(150)]
    [Display(Name = "E-mail")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Informe seu telefone/WhatsApp.")]
    [StringLength(40)]
    [Display(Name = "Telefone / WhatsApp")]
    public string Telefone { get; set; } = string.Empty;

    public List<ItemCarrinho> Itens { get; set; } = new();

    /// <summary>Total a pagar (já com o desconto do cupom, se houver).</summary>
    public decimal Total { get; set; }

    // ── Cupom de desconto (preenchido quando um cupom válido está aplicado) ──
    /// <summary>Soma dos preços cheios dos itens, antes do cupom.</summary>
    public decimal TotalOriginal { get; set; }
    public string? CupomCodigo { get; set; }
    public int? DescontoPercentual { get; set; }
    public decimal DescontoValor { get; set; }
}

/// <summary>Dados do hot site dinâmico do TDS Pass (plano + cursos incluídos).</summary>
public class PassHotsiteViewModel
{
    public PlanoAssinatura Plano { get; set; } = null!;
    public List<CursoOnline> Cursos { get; set; } = new();
}

public class AssinarViewModel
{
    [Required(ErrorMessage = "Informe seu nome.")]
    [StringLength(150)]
    [Display(Name = "Nome completo")]
    public string Nome { get; set; } = string.Empty;

    [Required(ErrorMessage = "Informe seu e-mail.")]
    [EmailAddress(ErrorMessage = "E-mail inválido.")]
    [StringLength(150)]
    [Display(Name = "E-mail")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Informe seu telefone/WhatsApp.")]
    [StringLength(40)]
    [Display(Name = "Telefone / WhatsApp")]
    public string Telefone { get; set; } = string.Empty;

    public PlanoAssinatura Plano { get; set; } = null!;

    /// <summary>Cupom de desconto digitado (campo oculto; só o global vale para o Pass).</summary>
    [StringLength(30)]
    public string? Cupom { get; set; }
}

public class ResgateViewModel
{
    [Required(ErrorMessage = "Informe o código do voucher.")]
    [StringLength(30)]
    [Display(Name = "Código do voucher")]
    public string Codigo { get; set; } = string.Empty;

    [Required(ErrorMessage = "Informe seu nome.")]
    [StringLength(150)]
    [Display(Name = "Nome completo")]
    public string Nome { get; set; } = string.Empty;

    [Required(ErrorMessage = "Informe seu e-mail.")]
    [EmailAddress(ErrorMessage = "E-mail inválido.")]
    [StringLength(150)]
    [Display(Name = "E-mail")]
    public string Email { get; set; } = string.Empty;
}
