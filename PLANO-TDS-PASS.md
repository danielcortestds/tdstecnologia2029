# PLANO — TDS Pass (assinatura anual / acesso a todos os cursos)

> Documento de planejamento. **Ainda não desenvolver** — roteiro para alinhar antes do código.
> Última atualização: 2026-11-25.

## 1. Visão geral e decisões travadas

**TDS Pass** = passe que dá acesso a **todos os cursos online** por um período.

| Item | Decisão |
|---|---|
| Nome | **TDS Pass** |
| Preço | **R$ 1.890** (pagamento único), **10× de R$ 189 sem juros** |
| Chamada de marketing | **"R$ 189/mês"** (deixar claro nos textos: "10× de R$ 189 · R$ 1.890", não é cobrança recorrente) |
| Cobrança | **Pagamento único** (reaproveita o checkout InfinitePay atual). Sem recorrência automática na v1. |
| Duração | **12 meses**, com **+6 meses grátis** possíveis (até 18) |
| Bônus +6 | **(c)** interruptor de lançamento **+** ajuste manual pelo admin |
| Escopo | **TODOS os cursos, inclusive os premium** (Mashup, EXIN). Sem exceções. |
| Ao expirar | Perde o acesso do Pass; mantém cursos comprados avulso (vitalícios) e **certificados já emitidos** |
| Certificados | Incluídos (regra dos 65% intacta) |
| Hotsite | Padrão **V2** em `/curso/tds-pass` (compra em `/assinar`) |
| Pix | Mantém **10% off** → **R$ 1.701 no Pix** |
| Aluno que já comprou avulso | **Sem reembolso**; ao assinar ganha os cursos novos + atualizações |

**Renovação (v1):** e-mail de aviso perto do vencimento + nova compra. (Recorrência automática = fase 2.)

---

## 2. Modelo de dados

### 2.1. Novas entidades

**`PlanoAssinatura`** (o *produto* — normalmente 1 registro ativo):
- `Id`
- `Nome` (ex.: "TDS Pass")
- `Slug` (ex.: `tds-pass`)
- `Descricao`
- `Preco` (decimal) = 1890
- `PrecoDe` (decimal?, âncora opcional)
- `DuracaoMeses` (int) = 12
- `BonusMeses` (int) = 6
- `BonusAtivo` (bool) — liga o bônus de lançamento
- `Ativo` (bool) — à venda
- `CriadoEm`, `AtualizadoEm`

**`Assinatura`** (a *instância* de um aluno):
- `Id`
- `AlunoId` → `Aluno`
- `PlanoAssinaturaId` → `PlanoAssinatura`
- `DataInicio` (DateTime)
- `DataFim` (DateTime) = Início + (Duracao + (BonusAtivo ? Bonus : 0)) meses
- `Status` (enum: Ativa / Expirada / Cancelada)
- `PedidoId` (int?) → `Pedido` (compra que originou)
- `CriadoEm`
- Método `AcessoValido()` → `Status == Ativa && hoje <= DataFim` (espelha o `MatriculaCurso.AcessoValido()`)

### 2.2. Ajustes em entidades existentes

- **`PedidoItem`**: adicionar `PlanoAssinaturaId` (int?, nullable). Um item passa a ser **um curso OU um plano**. (`CursoOnlineId` já existe; fica nullable ou convive.)
- **`CursoOnline`** (opcional, à prova de futuro): `IncluiNoPass` (bool, default **true**). Hoje todos = true; serve só se um dia quiser excluir algum. *Pode ficar para depois — a v1 libera todos.*

---

## 3. Migrations

1. `AddTdsPass` — cria `PlanoAssinatura` + `Assinatura` (+ FKs), adiciona `PedidoItem.PlanoAssinaturaId`.
2. (Opcional) `AddCursoIncluiNoPass`.
3. Seed: criar o `PlanoAssinatura` "TDS Pass" (slug `tds-pass`, 1890, 12+6, BonusAtivo=true no lançamento) em `Data/SeedCursosOnline.cs` ou novo `SeedPlanos.cs` — idempotente por slug, como os cursos.

---

## 4. Fluxo de compra

Reaproveita o checkout atual; o Pass é comprado **sozinho** (não mistura com carrinho de cursos — quem assina não precisa de curso avulso).

1. **Entrada:** `GET /assinar` (ou `/assinar/tds-pass`) em `LojaController` → monta um `Pedido` com um `PedidoItem` do plano e vai para `/Loja/Checkout` (mesma tela, com o item "TDS Pass").
2. **Pagamento:** InfinitePay, igual aos cursos. O `Id` do pedido vai na URL do webhook/retorno (padrão `loja-match-v4-id-na-url` já existente).
3. **Confirmação (webhook `/Loja/Webhook/{id}`):** ao confirmar, se o pedido é de plano → chamar **`MatriculaService.ProvisionarAssinaturaAsync(pedido)`** (novo método, espelhando `ProvisionarAsync`):
   - Cria/recupera o `Aluno` (mesmo mecanismo de senha + e-mail de acesso).
   - Cria a `Assinatura` com `DataFim` calculado.
   - Envia e-mail de boas-vindas do Pass (novo template em `EmailSender`).
   - É **idempotente** (não duplica assinatura se o webhook repetir).
4. **Retorno** (`/Loja/Retorno/{id}`): tela "Assinatura confirmada — acesse todos os cursos".

> Observação: a diferença do Pix (desconto do Pix) e a tolerância de valor do webhook seguem as mesmas regras já documentadas do checkout.

---

## 5. Controle de acesso (a mudança central)

Hoje o acesso a um curso = existe `MatriculaCurso` válida. Centralizar numa única função:

```
AcessoService.AlunoTemAcesso(alunoId, cursoOnlineId):
    return matriculaValida(aluno, curso)            // já existe
        || assinaturaAtiva(aluno)                   // novo: Assinatura.AcessoValido()
```

Pontos que passam a usar essa função:
- **Dashboard "Meus Cursos"** (Área do Aluno): assinante enxerga **todos os cursos publicados** (não só os matriculados).
- **Player / acesso à lição** (abrir aula, materiais).
- **Emissão de certificado**: confirmar que a regra olha o **progresso (65%)**, não o tipo de liberação — assim o assinante emite normalmente. *(Validar em `CertificadoService`.)*

Vantagens: **curso novo entra automático** no Pass; quem comprou avulso mantém o vitalício; expiração controlada por uma data.

---

## 6. Ciclo de vida, expiração e bônus

- **Ativa:** `Status == Ativa && hoje <= DataFim`. Acesso total.
- **Expiração:** verificada **no acesso** (não precisa de job para bloquear). Um job diário pode só marcar `Status = Expirada` para relatórios.
- **Bônus +6:** no cálculo da `DataFim` na compra (`BonusAtivo`). Admin também pode **estender `DataFim` manualmente** (cortesia/suporte/renovação).
- **Aviso de vencimento (fase 2):** tarefa agendada que, a X dias do `DataFim`, dispara e-mail de renovação.

---

## 7. Painel Admin

- **Admin → Assinaturas (TDS Pass):**
  - Configurar o plano: preço, PrecoDe, duração, bônus (ligar/desligar), ativo.
  - Lista de assinaturas: aluno, início, fim, status; ações **estender data** e **cancelar**.
  - Botão "liberar manual" (espelho do "Confirmar e liberar" dos pedidos) para casos sem webhook.
- Reaproveitar o layout de **Admin → Loja & Pagamentos**.

---

## 8. Hotsite + vitrine

- **Hotsite do Pass** no padrão **V2**, em `wwwroot/curso/tds-pass/` (ou `/pass/`). CTA "Assinar" → `/assinar`. Destaque: "todos os cursos, inclusive os premium", lista de cursos inclusos, âncora de preço (soma dos cursos vs R$ 1.890/ano), FAQ (o que acontece ao vencer, certificados, etc.).
- **Home:** faixa/card de destaque do TDS Pass acima da vitrine de cursos ("Assine e tenha acesso a tudo").
- O `HotsiteController` serve `/curso/{slug}` por pasta → hotsite em **`/curso/tds-pass`**; compra em **`/assinar`** (endpoint dedicado que cria a assinatura).

---

## 9. Preço e marketing

- Checkout/vitrine mostram **"10× de R$ 189 · R$ 1.890 à vista · R$ 1.701 no Pix (10% off)"** (mesmos helpers de parcelamento/Pix da home).
- Âncora: "Mais de R$ _X_ mil em cursos. No TDS Pass, R$ 1.890 por 12 meses (+6 de bônus)."
- Deixar explícito que **é compra única parcelada**, não assinatura recorrente.

---

## 10. Fases de entrega

**Fase 1 (MVP vendável):**
1. Migrations + entidades + seed do plano.
2. `PedidoItem.PlanoAssinaturaId` + compra `/assinar` + checkout.
3. `ProvisionarAssinaturaAsync` + e-mail de boas-vindas + idempotência.
4. `AcessoService` (matrícula OU assinatura) aplicado no dashboard, player e certificado.
5. Dashboard do aluno mostra todos os cursos para assinante.
6. Admin: configurar plano + listar/estender/cancelar + liberar manual.
7. Hotsite V2 do Pass + destaque na home.

**Fase 2:**
- E-mail de aviso de vencimento (tarefa agendada).
- Recorrência automática (tokenização/renovação) — se um dia quiser.
- `IncluiNoPass` por curso (se precisar excluir algum).

---

## 11. Decisões finais (confirmadas 2026-11-25)

- **Pix:** mantém os **10% off** também no Pass → **R$ 1.701 no Pix** (regra de Pix igual à dos cursos).
- **Rotas:** hotsite em **`/curso/tds-pass`** (servido por pasta, como os outros) e compra em **`/assinar`**.
- **Aluno que já comprou avulso:** **sem reembolso**. Ao assinar, passa a ter acesso a **todos os cursos novos que entrarem** e às **atualizações dos cursos que já comprou** (conteúdo atualizado vale para todos com acesso).
- **Certificado:** **continua válido mesmo após o vencimento** do Pass. Os já emitidos permanecem; emissão nova vale durante a vigência (ou com matrícula avulsa). *(Validar a regra dos 65% em `CertificadoService`.)*
- **"R$ 189/mês":** manter o cuidado de texto — é 10×, não mensalidade recorrente.
