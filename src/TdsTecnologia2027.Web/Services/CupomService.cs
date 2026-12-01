using Microsoft.EntityFrameworkCore;
using TdsTecnologia2027.Web.Data;
using TdsTecnologia2027.Web.Models;

namespace TdsTecnologia2027.Web.Services;

/// <summary>
/// Valida e aplica cupons de desconto (<see cref="TipoVoucher.Desconto"/>) no checkout
/// da loja e na assinatura do TDS Pass. Cupom global (sem curso) vale para tudo;
/// cupom por curso só incide no curso escolhido.
/// </summary>
public class CupomService
{
    private readonly ApplicationDbContext _db;

    public CupomService(ApplicationDbContext db) => _db = db;

    /// <summary>Normaliza o código como ele é guardado/comparado (sem espaços, maiúsculo).</summary>
    public static string Normalizar(string? codigo) =>
        (codigo ?? string.Empty).Trim().ToUpperInvariant();

    /// <summary>
    /// Busca um cupom de desconto pelo código e devolve-o se estiver disponível
    /// (ativo, dentro da validade e com usos restantes). Caso contrário, null.
    /// </summary>
    public async Task<Voucher?> ObterValidoAsync(string? codigo)
    {
        var cod = Normalizar(codigo);
        if (cod.Length == 0) return null;

        var v = await _db.Vouchers.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Codigo == cod && x.Tipo == TipoVoucher.Desconto);

        return v != null && v.Disponivel() ? v : null;
    }

    /// <summary>Preço após aplicar o percentual de desconto (arredondado a 2 casas).</summary>
    public static decimal PrecoComDesconto(decimal preco, int pct) =>
        decimal.Round(preco * (100 - pct) / 100m, 2);
}
