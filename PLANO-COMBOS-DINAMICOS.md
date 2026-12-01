# Plano de implantação — Combos dinâmicos (pacotes de cursos)

> Status: **aguardando revisão do Daniel**. Implementação começa hoje à noite, após o "ok".
> Pré-combinado: combos (compra única, acesso vitalício), venda no cartão em 10×, valores **dinâmicos** (calculados dos cursos), Profissional = todos os cursos com o maior desconto.

---

## 1. Conceito (já aprovado)

Três combos **cumulativos**, definidos por um **nível** em cada curso:

| Combo | Inclui cursos de nível | Desconto (parâmetro fixo) |
|---|---|---|
| **Standard** | Standard | ~33% |
| **Essencial** | Standard + Essencial | ~42% |
| **Profissional** | Standard + Essencial + Profissional (= todos) | ~68% |

O sistema **calcula sozinho** a partir dos cursos de cada combo:
- Soma avulsa (preços somados)
- Preço do combo = soma × (1 − desconto%), arredondado
- Economia em R$ e em %
- Carga horária total (horas somadas)
- Parcela 10× = preço ÷ 10

Curso novo → você escolhe o nível dele → entra nos combos certos → **todos os números se atualizam sozinhos**. O Profissional sempre incorpora os novos (é "todos").

### Distribuição de nível dos 10 cursos de hoje
- **Standard:** Lógica de Programação LPE · Python Essencial · ChatGPT e Claude no Trabalho
- **Essencial:** Power BI Essencial · QlikSense Essencial
- **Profissional:** QlikSense Mashup Developer · EXIN LGPD · Engenharia de Prompt · Microsoft 365 · EXIN BCS AI Foundation

### Foto de hoje (será recalculada automaticamente)
| Combo | Cursos | Horas | 10× | À vista | Economia |
|---|---|---|---|---|---|
| Standard | 3 | 96 h | 10× R$ 119 | R$ 1.190 | R$ 580 (33%) |
| Essencial | 5 | 156 h | 10× R$ 219 | R$ 2.190 | R$ 1.560 (42%) |
| Profissional | 10 | 248 h | 10× R$ 269 | R$ 2.690 | R$ 5.610 (68%) |

---

## 2. O que muda no sistema (técnico)

### 2.1 Banco de dados
- `CursoOnline`: novo campo **`NivelCombo`** (enum `Standard=0, Essencial=1, Profissional=2`). É o combo **mínimo** em que o curso aparece. Padrão para curso novo: **Profissional** (só entra no topo até você promover).
- Nova entidade **`Combo`**: `Id, Nome, Slug, Descricao, Nivel (0/1/2), DescontoPercent, Cor, Icone, Ordem, Ativo`.
  - Os cursos de um combo = todos os `CursoOnline` com `NivelCombo <= Combo.Nivel`, publicados e à venda.
- Migrations: `AddNivelComboCurso`, `AddCombos`.
- Seed `SeedCombos` (idempotente): cria os 3 combos com os descontos padrão (33/42/68) e já ajusta o `NivelCombo` dos 10 cursos atuais conforme a tabela acima.

### 2.2 Serviço de cálculo — `ComboService`
Para cada combo, calcula (sempre ao vivo, nada fixo):
- lista de cursos, `somaAvulsa`, `horasTotais`, `precoCombo` (arredondado p/ múltiplo de R$ 10), `economiaValor`, `economiaPct`, `parcela10x`.
- Regra de arredondamento e piso (ex.: nunca ficar mais caro que comprar avulso; esconder combo com < 2 cursos).

### 2.3 Compra do combo (checkout)
Reaproveita o que já existe (carrinho, InfinitePay, liberação de acesso):
- Rota **`/comprar-combo/{slug}`** → monta um `Pedido` com os cursos do combo como itens e **Total = preço do combo** (não a soma), com rótulo "Combo Profissional (10 cursos)".
- Link InfinitePay com **uma linha** = o combo, no valor do combo (fatura limpa).
- No pagamento aprovado (webhook) → `MatriculaService.ProvisionarAsync` libera **todos os cursos do combo** de uma vez (já aceita lista hoje). Idempotente: se o aluno já tem algum curso, não duplica.
- Tela de checkout mostra "Combo X — N cursos, N horas" + preço + 10×.

### 2.4 Home (catálogo)
- Novo bloco **"Economize com os pacotes"** logo abaixo da vitrine de cursos online, com os 3 cards (igual ao mockup aprovado): nome, carga horária em destaque, 10×, à vista, economia, e **Profissional destacado** ("Melhor valor").
- Números vêm do `ComboService` (dinâmicos). Botão "Comprar combo" → `/comprar-combo/{slug}`.
- Mantém intacto: carrossel do topo e o filtro de trilhas.

### 2.5 Admin
- Form do curso (`_FormCursoOnline`): novo campo **"Nível do combo"** (Standard / Essencial / Profissional).
- Nova tela **Admin → Combos**: editar nome, descrição, **% de desconto**, cor/ícone e ativo de cada combo, com **prévia ao vivo** do preço/horas/economia calculados. Assim você mexe nos descontos sem depender de mim.

---

## 3. Ordem de execução (fases)

1. **Modelo + banco + cálculo** — campo `NivelCombo`, entidade `Combo`, migrations, `SeedCombos`, `ComboService`. Validar os números localmente (bater com a tabela "foto de hoje").
2. **Bloco na home** — os 3 cards dinâmicos abaixo da vitrine. Preview.
3. **Compra do combo** — rota + checkout + liberação de todos os cursos. Teste local do fluxo (o pagamento real é testado no ar, como já fizemos com a InfinitePay).
4. **Admin** — campo "Nível do combo" no curso + tela de Combos (editar descontos com prévia).
5. **Deploy + teste real** — publicar e fazer uma compra-teste de combo (Pix/cartão) confirmando que libera todos os cursos.

Cada fase: build local → **preview** → seu ok → publica (mesmo ritmo de sempre).

---

## 4. Pontos a confirmar hoje à noite
1. **Padrão de curso novo:** nasce no nível **Profissional** (só no combo maior) até você promover? (sugestão: sim)
2. **Arredondamento do preço:** múltiplo de R$ 10 e parcela "redonda" (ex.: 10× R$ 269)? 
3. **Descontos finais:** manter 33% / 42% / **68%** (Profissional)? (você pediu o Profissional ainda mais barato — dá pra 68–70%)
4. **Nomes/【ícones/cores** dos combos (hoje: Standard, Essencial, Profissional).
5. Mostrar aviso **"você já tem X destes cursos"** para quem já comprou algo? (bom pra conversão, opcional)

---

## 5. Observação de escopo
Diferente dos botões de trilha (que foram só front-end), os combos mexem em **back-end** (modelo, migration, checkout, admin) — mas reaproveitam carrinho, InfinitePay e liberação de acesso que já funcionam. É um build maior, por fases, com preview a cada etapa.
