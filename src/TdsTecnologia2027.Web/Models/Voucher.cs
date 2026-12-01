using System.ComponentModel.DataAnnotations;

namespace TdsTecnologia2027.Web.Models;

/// <summary>Tipo de voucher: libera acesso grátis ou dá desconto no checkout.</summary>
public enum TipoVoucher
{
    /// <summary>Código resgatado em /Voucher/Resgatar que libera 1 curso de graça.</summary>
    Acesso = 0,
    /// <summary>Cupom digitado no checkout que dá % de desconto (global ou por curso).</summary>
    Desconto = 1
}

/// <summary>
/// Voucher: código com dois usos possíveis (ver <see cref="TipoVoucher"/>).
///  • <b>Acesso</b>: o aluno resgata e o curso é liberado sem comprar (cortesia, parceria).
///  • <b>Desconto</b>: o cliente digita no checkout e ganha % de desconto — global
///    (<see cref="CursoOnlineId"/> null, vale p/ qualquer curso e o TDS Pass) ou por curso.
/// </summary>
public class Voucher
{
    public int Id { get; set; }

    [Required]
    [StringLength(30)]
    [Display(Name = "Código")]
    public string Codigo { get; set; } = string.Empty;

    [Display(Name = "Tipo")]
    public TipoVoucher Tipo { get; set; } = TipoVoucher.Acesso;

    /// <summary>
    /// Curso do voucher. Obrigatório no tipo <see cref="TipoVoucher.Acesso"/>;
    /// no tipo <see cref="TipoVoucher.Desconto"/> é opcional (null = global).
    /// </summary>
    public int? CursoOnlineId { get; set; }
    public CursoOnline? CursoOnline { get; set; }

    /// <summary>Percentual de desconto (1–100). Usado só no tipo <see cref="TipoVoucher.Desconto"/>.</summary>
    [Range(1, 100)]
    [Display(Name = "Desconto (%)")]
    public int? DescontoPercentual { get; set; }

    [Display(Name = "Validade (opcional)")]
    [DataType(DataType.Date)]
    public DateTime? Validade { get; set; }

    [Display(Name = "Usos máximos")]
    [Range(1, 100000)]
    public int UsosMaximos { get; set; } = 1;

    [Display(Name = "Usos feitos")]
    public int UsosFeitos { get; set; }

    [Display(Name = "Ativo")]
    public bool Ativo { get; set; } = true;

    [StringLength(200)]
    [Display(Name = "Observação")]
    public string? Observacao { get; set; }

    public DateTime CriadoEm { get; set; } = DateTime.Now;

    public ICollection<VoucherResgate> Resgates { get; set; } = new List<VoucherResgate>();

    /// <summary>True se o voucher ainda pode ser resgatado/usado hoje.</summary>
    public bool Disponivel()
    {
        if (!Ativo) return false;
        if (UsosFeitos >= UsosMaximos) return false;
        if (Validade.HasValue && DateTime.Today > Validade.Value.Date) return false;
        return true;
    }

    public bool EhDesconto => Tipo == TipoVoucher.Desconto;

    /// <summary>Cupom de desconto válido que incide sobre o curso informado (global ou específico).</summary>
    public bool AplicaAoCurso(int cursoId) =>
        EhDesconto && Disponivel() && (CursoOnlineId == null || CursoOnlineId == cursoId);

    /// <summary>Cupom de desconto válido que incide sobre o TDS Pass (só o global vale).</summary>
    public bool AplicaAoPass() =>
        EhDesconto && Disponivel() && CursoOnlineId == null;
}

/// <summary>Registro de cada resgate de um voucher (auditoria).</summary>
public class VoucherResgate
{
    public int Id { get; set; }

    public int VoucherId { get; set; }
    public Voucher? Voucher { get; set; }

    [Required]
    [StringLength(150)]
    public string Email { get; set; } = string.Empty;

    [StringLength(150)]
    public string? Nome { get; set; }

    public int? AlunoId { get; set; }

    public DateTime ResgatadoEm { get; set; } = DateTime.Now;
}
