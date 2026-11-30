# Relatório — Padronização do rastreamento (GTM/dataLayer) das páginas de curso

**Site:** https://www.tdstecnologia.com.br · **Contêiner:** GTM-55XMGSDF (GA4 G-8CSWJ5JRJE, Meta Pixel 450790783403853, Clarity)
**Data:** 30/11/2026 · **Escopo:** padrão de Data Layer para todas as páginas de curso, botões de compra, checkout e confirmação.

> **Premissas respeitadas:** o snippet do GTM **não** foi alterado; GA4, Pixel e Clarity **não** foram adicionados direto no código (continuam saindo pelo GTM); o site apenas **fornece os dados** no formato combinado. Nenhum preço ou cadastro de curso foi alterado.

---

## Padrão de Data Layer implementado

Em toda página de curso, o push abaixo é o **primeiro** script do `<head>`, antes do snippet do GTM:

```js
window.dataLayer.push({
  curso_slug: 'power-bi-essencial',   // = slug da URL
  curso_nome: 'Power BI Essencial',
  curso_valor: 990.00,                // preço total vigente, número com ponto
  curso_valor_pix: 891.00,            // preço à vista no Pix
  curso_moeda: 'BRL',
  hotsite_versao: 'power-bi-essencial-v1'
});
```

Eventos no funil:

| Evento | Onde dispara | Campos |
|---|---|---|
| (dados do curso) | toda página de curso + checkout | curso_slug, curso_nome, curso_valor, curso_valor_pix, curso_moeda, hotsite_versao |
| `begin_checkout` | checkout (já existia) | ecommerce.value, items[] |
| `add_payment_info` | clique em “Ir para o pagamento” / “Assinar” | curso_slug, curso_valor, curso_moeda |
| `purchase` | página de confirmação (pagamento aprovado) | transaction_id, value, currency, payment_type, curso_slug, curso_nome |

`purchase` dispara **1× por pedido** (dedup via `sessionStorage`, pois a tela “processando” recarrega sozinha).

---

## A. Inventário das páginas de curso

Todos os slugs estão **à venda em produção** e os preços exibidos **conferem com o checkout real** (verificado em 30/11/2026). Checkout de todos: `/comprar/{slug}` → `/Loja/Checkout?curso={slug}`.

| Curso | Slug | URL | Versões | Valor (total) | Pix | Parcela | Botões `tds-purchase` | Rastreamento |
|---|---|---|---|---|---|---|---|---|
| ChatGPT e Claude no Trabalho | chatgpt-e-claude-no-trabalho | /curso/chatgpt-e-claude-no-trabalho/ | — | R$ 390,00 | R$ 351,00 | 10× R$ 39 | 3 | OK |
| Claude Code Sem Programar | claude-code-sem-programar | /curso/claude-code-sem-programar/ | — | R$ 590,00 | R$ 531,00 | 10× R$ 59 | 3 | OK |
| Engenharia de Prompt para Empresas | engenharia-de-prompt-para-empresas | /curso/engenharia-de-prompt-para-empresas/ | — | R$ 390,00 | R$ 351,00 | 10× R$ 39 | 3 | OK |
| EXIN BCS AI Foundation | exin-bcs-ai-foundation | /curso/exin-bcs-ai-foundation/ | — | R$ 990,00 | R$ 891,00 | 10× R$ 99 | 3 | OK |
| EXIN LGPD — Proteção de Dados | lgpd-protecao-de-dados | /curso/lgpd-protecao-de-dados/ | — | R$ 990,00 | R$ 891,00 | 10× R$ 99 | 4 | OK |
| Lógica de Programação (LPE) | lpe | /curso/lpe/ | — | R$ 199,00 | R$ 179,10 | 10× R$ 19,90 | 4 | OK |
| Microsoft 365 na Prática | microsoft-365-na-pratica | /curso/microsoft-365-na-pratica/ | — | R$ 590,00 | R$ 531,00 | 10× R$ 59 | 3 | OK |
| Power BI Avançado | power-bi-avancado | /curso/power-bi-avancado/ | — | R$ 990,00 | R$ 891,00 | 10× R$ 99 | 3 | OK |
| Power BI Essencial | power-bi-essencial | /curso/power-bi-essencial/ | v2, v3 | R$ 990,00 | R$ 891,00 | 10× R$ 99 | 4 (v2: 4 · v3: 7) | OK |
| Python Essencial | python-essencial | /curso/python-essencial/ | — | R$ 990,00 | R$ 891,00 | 10× R$ 99 | 3 | OK |
| Qlik Sense Essencial | qliksense-essencial | /curso/qliksense-essencial/ | — | R$ 990,00 | R$ 891,00 | 10× R$ 99 | 3 | OK |
| QlikSense Mashup Developer | qliksense-mashup-developer | /curso/qliksense-mashup-developer/ | — | R$ 1.590,00 | R$ 1.431,00 | 10× R$ 159 | 4 | OK |
| SQL Básico | sql-basico | /curso/sql-basico/ | — | R$ 590,00 | R$ 531,00 | 10× R$ 59 | 3 | OK |
| **TDS Pass** (assinatura) | tds-pass | /curso/tds-pass (dinâmica) | — | R$ 1.890,00 | R$ 1.701,00 | 10× R$ 189 | 4 | OK |

“Rastreamento OK” = push dos dados do curso presente, todos os botões de compra com classe `tds-purchase` + `data-curso`/`data-curso-valor`, e checkout com `?curso={slug}`.
As versões de teste `power-bi-essencial/v2` e `/v3` receberam `<meta name="robots" content="noindex">`.

---

## B. Fluxo de compra

- **Gateway:** InfinitePay (link de pagamento). Formas: **Pix, cartão e boleto**. O desconto do Pix é aplicado **no lado da InfinitePay** (não no nosso payload).
- **Confirmação (aprovado):** `GET /Loja/Retorno/{id}`, estado **“pago”** — é aqui que dispara o `purchase`.
- **Pendente (Pix/boleto aguardando):** a **mesma** URL `/Loja/Retorno/{id}`, estado **“processando”** (recarrega a cada 5s, até ~2 min). Quando o webhook confirma, vira “pago”. O `purchase` **não** dispara enquanto pendente.
- **Webhook:** `POST /Loja/Webhook/{id}` (a InfinitePay avisa o pagamento aprovado; casamos pelo nosso `Id` na URL).
- **Fluxo /assinar (TDS Pass), passo a passo:**
  1. Botão **Assinar** (`/assinar`) na página `/curso/tds-pass`.
  2. `GET /assinar` → formulário (nome, e-mail, telefone). Aqui empurramos `curso_slug: 'tds-pass'` e os dados do plano.
  3. `POST /assinar` → cria o pedido (1 item = plano), gera o link InfinitePay e redireciona para o pagamento. No clique, dispara `add_payment_info`.
  4. Pago → `/Loja/Retorno/{id}` “pago” → `purchase` (curso_slug `tds-pass`) e liberação da assinatura.
- **Carrinho (bug do R$ 1.980 — corrigido):** “Comprar agora” (`/comprar/{slug}`) agora **zera o carrinho** antes de adicionar, então o checkout contém **só** aquele curso. A “sacola” (botão **Adicionar** da vitrine) continua multi-item. Também corrigi o botão **esvaziar carrinho**, que não estava limpando de fato.

---

## C. O que foi alterado

**Páginas estáticas (13 hot sites + `power-bi-essencial/v2` e `/v3`)** — `wwwroot/curso/{slug}/index.html`:
- push dos dados do curso no `<head>` (antes do GTM);
- `data-curso` + `data-curso-valor` em cada botão `.tds-purchase`;
- `noindex` nas versões v2/v3.

**Páginas dinâmicas (servidor):**
- `Controllers/LojaController.cs` — `ComprarAgora` zera o carrinho antes de adicionar; ação `Limpar` corrigida; novos helpers `MontarCursoDataLayerJson` (checkout), `MontarPurchaseJsonAsync` e `MapearMetodoPagamento` (confirmação); ViewBags `CursoDataLayerJson` e `PurchaseJson`.
- `Views/Loja/Checkout.cshtml` — `id="checkout-form"`, push dos dados do curso e `add_payment_info` (em IIFE, para não colidir com variáveis globais).
- `Views/Loja/Assinar.cshtml` — idem, para o TDS Pass.
- `Views/Loja/Retorno.cshtml` — push `purchase` no estado “pago”, 1× por pedido (dedup em `sessionStorage`).
- `Views/Pass/Index.cshtml` (+ `PassController`) — push completo dos dados + `tds-purchase`/`data-*` nos botões Assinar.

**Onde ficam preço e nome (fonte de verdade):**
- Cursos vendáveis: entidade **`CursoOnline`** (campo `Preco`) no banco (SQLite), editável em **Admin → Cursos online**.
- Assinatura: entidade **`PlanoAssinatura`** (campo `Preco`), slug `tds-pass`.
- **Pix e parcelamento não são campos** — derivam do preço: Pix = `Preco × 0,9`; parcela = `Preco ÷ 10`.
- As páginas dinâmicas (Pass, checkout, confirmação) leem o preço **do banco**. Os hot sites estáticos têm o preço digitado no HTML — hoje **conferem** com o banco (ver seção E).

---

## D. Evidências (Data Layer capturado no navegador)

**Hot site estático** — `/curso/power-bi-essencial/`:
```json
{ "curso_slug":"power-bi-essencial","curso_nome":"Power BI Essencial","curso_valor":990,
  "curso_valor_pix":891,"curso_moeda":"BRL","hotsite_versao":"power-bi-essencial-v1" }
// 4 botões .tds-purchase, todos com data-curso="power-bi-essencial" data-curso-valor="990.00"
```
**Página dinâmica** — `/curso/tds-pass`:
```json
{ "curso_slug":"tds-pass","curso_nome":"TDS Pass","curso_valor":1890,"curso_valor_pix":1701,
  "curso_moeda":"BRL","hotsite_versao":"tds-pass-v1" }  // 4 botões Assinar marcados
```
**Checkout** — `/Loja/Checkout?curso=python-essencial`:
```json
begin_checkout: { ecommerce.value: 990, items: 1 }
curso:          { curso_slug:"python-essencial", curso_valor:990, curso_valor_pix:891, curso_moeda:"BRL" }
add_payment_info (ao enviar): { curso_slug:"python-essencial", curso_valor:990, curso_moeda:"BRL" }
```
**Fix do carrinho (verificado):** comprar Power BI e depois Python deixa **só** Python no checkout (R$ 990, não R$ 1.980).

**`purchase`:** validado por revisão de código + build (espelha o `begin_checkout`, que está funcionando). A validação ao vivo precisa de um **pedido de teste** até a confirmação — recomendo fazer no **Tag Assistant** (modo preview do GTM-55XMGSDF) com uma transação de teste, para ver o `purchase` disparar 1×. Não disparei um `purchase` de teste de propósito para **não poluir** o GA4/Meta reais com uma conversão falsa.

---

## E. Pendências e pontos de atenção

1. **`hotsite_versao` normalizado** para `<slug>-vN`. Mudaram só duas: `power-bi-v2` → `power-bi-essencial-v2` e `power-bi-v3` → `power-bi-essencial-v3`. Se houver no GTM alguma variável/experimento preso aos nomes antigos, atualizar.
2. **Fonte única (hot sites estáticos):** os preços dos hot sites são digitados no HTML e **hoje batem** com o banco. Mas se um preço mudar em **Admin → Cursos online**, o hot site (e o `curso_valor` do rastreamento) **não** atualiza sozinho — é preciso editar a página também. Projeto futuro: servir os hot sites de forma dinâmica para herdar o preço do cadastro.
3. **TDS Pass sem `?curso=tds-pass` literal na URL:** o `/assinar` vai direto à InfinitePay e não passa pelo `/Loja/Checkout`. A identificação do curso é feita pelo Data Layer (`curso_slug: 'tds-pass'`), não pela query string.
4. **`payment_type`:** vem do `capture_method` da InfinitePay, normalizado (`pix`→pix, `credit*`→cartao, `boleto`→boleto). Se a InfinitePay não enviar o método no webhook, `payment_type` fica vazio. Confirmar o código exato do boleto quando houver uma venda nesse meio.
5. **`value` do `purchase`:** usa o **valor recebido** (no Pix, já com o desconto) quando disponível; senão, o **total**. Confirmar se é o esperado para cartão (total parcelado).
6. **Vitrine da home — botão “Adicionar”:** não recebeu `tds-purchase` por ser *adicionar ao carrinho* (evento `add_to_cart`), não compra direta. Dá para instrumentar `add_to_cart` depois, se quiser.
7. **Tráfego de localhost nos testes:** a validação rodou com o **contêiner GTM real** a partir do localhost, então alguns eventos de teste (`begin_checkout`, `add_payment_info`, dados do curso) podem ter chegado ao GA4/Meta/Clarity vindos de `localhost`. Recomendo um **filtro de tráfego interno** no GA4 (excluir localhost) para não contar esses testes.
8. **GTM (contêiner):** não foi tocado, conforme combinado. As **Tags/Triggers/Variáveis** que *leem* esse Data Layer são responsabilidade do consultor — este trabalho entrega os dados no formato; o disparo das tags deve ser conferido no Tag Assistant.
