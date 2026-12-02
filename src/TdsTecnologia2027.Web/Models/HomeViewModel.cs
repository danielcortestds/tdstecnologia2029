namespace TdsTecnologia2027.Web.Models;

/// <summary>
/// Dados da página principal: cursos online à venda (destaque) e cursos
/// presenciais (bloco secundário / turmas fechadas).
/// </summary>
public class HomeViewModel
{
    public IReadOnlyList<CursoOnline> CursosOnline { get; set; } = new List<CursoOnline>();
    public IReadOnlyList<Curso> CursosPresenciais { get; set; } = new List<Curso>();

    /// <summary>Plano de assinatura ativo (TDS Pass), para exibir o preço na vitrine. Pode ser null.</summary>
    public PlanoAssinatura? PlanoPass { get; set; }

    /// <summary>Token de tempo anti-spam para o campo oculto do formulário de contato.</summary>
    public string ContatoToken { get; set; } = string.Empty;
}
