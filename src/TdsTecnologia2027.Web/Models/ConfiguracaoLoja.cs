using System.ComponentModel.DataAnnotations;

namespace TdsTecnologia2027.Web.Models;

/// <summary>
/// Credenciais da loja / InfinitePay. Uma única linha, editável em
/// Admin → Loja. O segredo fica no banco (não em código), como a de e-mail.
/// </summary>
public class ConfiguracaoLoja
{
    public int Id { get; set; }

    /// <summary>InfiniteTag da conta (sem o "$"). Identifica o recebedor.</summary>
    [StringLength(80)]
    [Display(Name = "InfiniteTag (sem o $)")]
    public string? Handle { get; set; }

    /// <summary>API Key do Checkout (gerada no app InfinitePay). Opcional.</summary>
    [StringLength(120)]
    [Display(Name = "API Key do Checkout")]
    public string? ApiKey { get; set; }

    [Display(Name = "Pagamento online ativo")]
    public bool Ativo { get; set; }

    /// <summary>True quando dá para gerar um link de pagamento.</summary>
    public bool EstaConfigurado => Ativo && !string.IsNullOrWhiteSpace(Handle);

    // ── Rastreamento de compra pelo servidor (Meta CAPI + GA4 Measurement Protocol) ──
    // Segredos ficam aqui (banco), como a ApiKey — nunca no código/repositório.

    /// <summary>Liga o envio da compra aprovada pelo servidor (além do navegador/GTM).</summary>
    [Display(Name = "Enviar compras pelo servidor (Meta/GA4)")]
    public bool RastreamentoServidorAtivo { get; set; }

    [StringLength(40)]
    [Display(Name = "Meta — Pixel ID")]
    public string? MetaPixelId { get; set; } = "450790783403853";

    /// <summary>Token da API de Conversões do Meta (segredo).</summary>
    [StringLength(400)]
    [Display(Name = "Meta — Token da API de Conversões")]
    public string? MetaAccessToken { get; set; }

    /// <summary>Código de evento de teste do Meta (ex.: TEST80912). Vazio em produção.</summary>
    [StringLength(40)]
    [Display(Name = "Meta — Código de evento de teste")]
    public string? MetaTestEventCode { get; set; }

    [StringLength(40)]
    [Display(Name = "GA4 — Measurement ID")]
    public string? Ga4MeasurementId { get; set; } = "G-8CSWJ5JRJE";

    /// <summary>Chave secreta do Measurement Protocol do GA4 (segredo).</summary>
    [StringLength(200)]
    [Display(Name = "GA4 — API Secret (Measurement Protocol)")]
    public string? Ga4ApiSecret { get; set; }

    /// <summary>True quando dá para enviar ao Meta pelo servidor.</summary>
    public bool MetaConfigurado =>
        RastreamentoServidorAtivo && !string.IsNullOrWhiteSpace(MetaPixelId) && !string.IsNullOrWhiteSpace(MetaAccessToken);

    /// <summary>True quando dá para enviar ao GA4 pelo servidor.</summary>
    public bool Ga4Configurado =>
        RastreamentoServidorAtivo && !string.IsNullOrWhiteSpace(Ga4MeasurementId) && !string.IsNullOrWhiteSpace(Ga4ApiSecret);
}
