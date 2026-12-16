using Microsoft.EntityFrameworkCore;
using TdsTecnologia2027.Web.Data;

namespace TdsTecnologia2027.Web.Services;

/// <summary>
/// Promoção "compre um, ganhe outro": quem compra um curso de um par configurado
/// ganha o outro curso do par (matrícula vitalícia), se o pedido foi criado até a
/// data-limite (horário de Cuiabá). Configuração em appsettings, seção "PromocaoBonus":
/// <code>
/// "PromocaoBonus": { "Ate": "2026-12-31", "Pares": [ "power-bi-essencial|python-essencial" ] }
/// </code>
/// Sem a seção (ou com "Ate" vazio/passado) nada é concedido. Não vale para o
/// resgate de vouchers: só é chamada na confirmação de pagamento.
/// </summary>
public static class PromocaoBonus
{
    private static readonly TimeZoneInfo? Cuiaba = TentarFuso("America/Cuiaba") ?? TentarFuso("Central Brazilian Standard Time");

    private static TimeZoneInfo? TentarFuso(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { return null; }
    }

    /// <summary>Data do pedido no horário de Cuiabá (o servidor pode estar em UTC).</summary>
    public static DateTime NoHorarioLocal(DateTime criadoEmServidor) =>
        Cuiaba == null
            ? criadoEmServidor
            : TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(criadoEmServidor, DateTimeKind.Local), Cuiaba);

    /// <summary>
    /// Regra pura: dados os slugs comprados, devolve os slugs de bônus a acrescentar.
    /// </summary>
    public static List<string> SlugsBonus(IEnumerable<string> slugsComprados, DateTime dataPedidoLocal,
        DateTime? ate, IEnumerable<string> pares)
    {
        var bonus = new List<string>();
        if (ate == null || dataPedidoLocal.Date > ate.Value.Date) return bonus;

        var comprados = new HashSet<string>(slugsComprados, StringComparer.OrdinalIgnoreCase);
        foreach (var par in pares)
        {
            var p = par.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (p.Length != 2) continue;
            if (comprados.Contains(p[0]) && !comprados.Contains(p[1])) bonus.Add(p[1]);
            else if (comprados.Contains(p[1]) && !comprados.Contains(p[0])) bonus.Add(p[0]);
        }
        return bonus.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Acrescenta aos cursos do pedido os cursos de bônus da promoção vigente.
    /// </summary>
    public static async Task<List<int>> ComBonusAsync(ApplicationDbContext db, IConfiguration cfg,
        DateTime criadoEm, List<int> cursoIds, ILogger logger, string referencia)
    {
        var secao = cfg.GetSection("PromocaoBonus");
        var ate = DateTime.TryParse(secao["Ate"], out var d) ? d : (DateTime?)null;
        var pares = secao.GetSection("Pares").Get<string[]>() ?? Array.Empty<string>();
        if (ate == null || pares.Length == 0 || cursoIds.Count == 0) return cursoIds;

        var slugsComprados = await db.CursosOnline.AsNoTracking()
            .Where(c => cursoIds.Contains(c.Id)).Select(c => c.Slug).ToListAsync();

        var slugsBonus = SlugsBonus(slugsComprados, NoHorarioLocal(criadoEm), ate, pares);
        if (slugsBonus.Count == 0) return cursoIds;

        var bonusIds = await db.CursosOnline.AsNoTracking()
            .Where(c => slugsBonus.Contains(c.Slug)).Select(c => c.Id).ToListAsync();

        logger.LogInformation("[TDS] Promoção: pedido {Ref} ganhou o(s) curso(s) bônus {Slugs}.",
            referencia, string.Join(", ", slugsBonus));
        return cursoIds.Concat(bonusIds).Distinct().ToList();
    }
}
