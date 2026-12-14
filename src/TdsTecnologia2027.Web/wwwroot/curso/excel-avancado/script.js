// ===== Hotsite dinâmico: Excel Avançado =====
// Os dados do curso (nome, descrições, carga horária, preços, módulos e aulas)
// vêm do Admin via /api/hotsite/{slug}. Mudou no Admin, a página acompanha.
// Se a API falhar, a página continua com os textos do HTML e a trilha abaixo.

const SLUG = (window.TDS_CONFIG && window.TDS_CONFIG.slug) || 'excel-avancado';

// Trilha de reserva (usada só se a API não responder).
const modulosReserva = [
  { titulo: "Nivelamento rápido", aulas: ["Células, intervalos e formatos de dados", "Fórmulas básicas: SOMA, MÉDIA, MÁXIMO, MÍNIMO e contagem", "Referências relativas, absolutas e mistas", "Atalhos essenciais no navegador"] },
  { titulo: "Organização e qualidade dos dados", aulas: ["Tabelas e referências estruturadas", "Classificação e filtros", "Validação de dados e listas suspensas", "Limpeza de dados: duplicatas, substituir e Preenchimento Relâmpago", "Nomes definidos e Gerenciador de Nomes"] },
  { titulo: "Lógica e condicionais", aulas: ["SE, SE aninhado e SES", "E, OU e NÃO combinados com SE", "SEERRO e SENÃODISP para tratar erros", "SOMASES, CONT.SES e MÉDIASES"] },
  { titulo: "Funções de pesquisa", aulas: ["PROCV e suas limitações", "ÍNDICE + CORRESP", "PROCX: busca à esquerda, valor padrão e busca aproximada", "CORRESPX e pesquisa bidimensional"] },
  { titulo: "Texto e datas", aulas: ["Limpeza de texto: ARRUMAR, MAIÚSCULA, PRI.MAIÚSCULA e SUBSTITUIR", "TEXTOANTES, TEXTODEPOIS e DIVIDIRTEXTO", "Datas: HOJE, DATADIF, FIMMÊS e DIATRABALHOTOTAL", "TEXTO para montar rótulos"] },
  { titulo: "Matrizes dinâmicas e fórmulas modernas", aulas: ["Derramamento (spill) e o operador #", "FILTRO, CLASSIFICAR, CLASSIFICARPOR e ÚNICO", "SEQUÊNCIA, EMPILHARV e EMPILHARH", "AGRUPARPOR e PIVOTAR: resumos por fórmula", "LET e LAMBDA: fórmulas legíveis e funções próprias"] },
  { titulo: "Análise e visualização", aulas: ["Tabela dinâmica no Excel para a web", "Segmentação de dados", "Gráficos: coluna, linha e combinado", "Formatação condicional avançada"] },
  { titulo: "Dashboard e colaboração", aulas: ["Planejando o dashboard", "Construindo o painel", "Protegendo o painel", "Compartilhando e colaborando"] },
  { titulo: "Projeto final", aulas: ["O enunciado do projeto final", "Resolução: limpando os dados", "Resolução: resumos, painel e entrega"] }
].map(m => ({ titulo: m.titulo, aulas: m.aulas.map(t => ({ titulo: t, duracao: 0 })) }));

const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const dois = n => String(n).padStart(2, '0');

function renderModulos(modulos) {
  document.querySelector('#modules').innerHTML = modulos.map((m, i) =>
    `<details><summary><span class="num">${dois(i + 1)}</span><span>${esc(m.titulo)}<small>${m.aulas.length} ${m.aulas.length === 1 ? 'AULA' : 'AULAS'}</small></span></summary>` +
    `<ul>${m.aulas.map(a => `<li>${esc(a.titulo)}${a.duracao ? `<em>${a.duracao} min</em>` : ''}</li>`).join('')}</ul></details>`
  ).join('');
}

function setTexto(chave, valor) {
  if (valor === null || valor === undefined || valor === '') return;
  document.querySelectorAll(`[data-cd="${chave}"]`).forEach(el => { el.textContent = valor; });
}

function aplicarDados(d) {
  setTexto('nome', d.nome);
  setTexto('nomeCaixaAlta', (d.nome || '').toUpperCase());
  setTexto('descricaoCurta', d.descricaoCurta);
  setTexto('descricaoCompleta', d.descricaoCompleta);
  if (d.cargaHoraria > 0) setTexto('cargaHoraria', d.cargaHoraria);
  if (d.totalAulas > 0) {
    ['totalAulas', 'totalAulas3'].forEach(k => setTexto(k, d.totalAulas));
    setTexto('totalAulas2', dois(d.totalAulas));
  }
  if (d.totalModulos > 0) {
    ['totalModulos', 'totalModulos3'].forEach(k => setTexto(k, d.totalModulos));
    setTexto('totalModulos2', dois(d.totalModulos));
  }
  if (d.modulos && d.modulos.length) renderModulos(d.modulos);
  if (d.nome) document.title = `${d.nome} | TDS Tecnologia`;

  // Preços (o servidor já injeta; aqui garante o valor mais recente).
  if (d.preco > 0) {
    document.querySelectorAll('[data-tp="parc"]').forEach(el => { el.textContent = d.parcelaTexto; });
    document.querySelectorAll('[data-tp="tot"]').forEach(el => { el.textContent = d.precoTexto; });
    document.querySelectorAll('[data-tp="pix"]').forEach(el => { el.textContent = d.pixTexto; });
    document.querySelectorAll('[data-curso-valor]').forEach(el => { el.setAttribute('data-curso-valor', Number(d.preco).toFixed(2)); });
  }
  const itemMaterial = document.querySelector('[data-cd="itemMaterial"]');
  if (itemMaterial && d.temMaterial === false) itemMaterial.style.display = 'none';
  renderAulasGratis(d.aulasGratis);
}

// ===== Aulas liberadas: as 2 primeiras aulas, grátis (player Vimeo em modal) =====
function renderAulasGratis(aulas) {
  const sec = document.querySelector('#aulas-gratis');
  const wrap = document.querySelector('#fl-cards');
  if (!sec || !wrap || !Array.isArray(aulas) || aulas.length === 0) return;
  wrap.innerHTML = aulas.map((a, i) => {
    const src = `https://player.vimeo.com/video/${encodeURIComponent(a.vimeoId)}` +
      (a.vimeoHash ? `?h=${encodeURIComponent(a.vimeoHash)}` : '');
    return `<button class="fl-card" type="button" data-fl-src="${esc(src)}" data-fl-title="${esc(a.titulo)}">` +
      `<span class="fl-play" aria-hidden="true">▶</span>` +
      `<span class="fl-num">AULA ${i + 1} · GRÁTIS</span>` +
      `<span class="fl-title">${esc(a.titulo)}</span></button>`;
  }).join('');
  wrap.querySelectorAll('[data-fl-src]').forEach(b =>
    b.addEventListener('click', () => abrirAula(b.dataset.flSrc, b.dataset.flTitle)));
  sec.hidden = false;
}
function abrirAula(src, titulo) {
  const modal = document.querySelector('#fl-modal');
  const player = document.querySelector('#fl-modal-player');
  const t = document.querySelector('#fl-modal-title');
  if (!modal || !player) return;
  if (t) t.textContent = titulo || '';
  const url = src + (src.includes('?') ? '&' : '?') + 'autoplay=1&texttrack=pt&title=0&byline=0&portrait=0&dnt=1';
  player.innerHTML = `<iframe src="${url}" title="${esc(titulo || 'Aula')}" allow="autoplay; fullscreen; picture-in-picture" allowfullscreen></iframe>`;
  modal.hidden = false;
  document.body.style.overflow = 'hidden';
}
function fecharAula() {
  const modal = document.querySelector('#fl-modal');
  const player = document.querySelector('#fl-modal-player');
  if (!modal) return;
  modal.hidden = true;
  if (player) player.innerHTML = '';   // para o vídeo ao fechar
  document.body.style.overflow = '';
}
document.querySelectorAll('[data-fl-close]').forEach(el => el.addEventListener('click', fecharAula));
document.addEventListener('keydown', e => { if (e.key === 'Escape') fecharAula(); });

renderModulos(modulosReserva);
fetch(`/api/hotsite/${encodeURIComponent(SLUG)}`, { headers: { Accept: 'application/json' } })
  .then(r => (r.ok ? r.json() : null))
  .then(d => { if (d) aplicarDados(d); })
  .catch(() => { /* mantém o conteúdo do HTML */ });

// ===== Vídeo promocional (Vimeo, pasta Hotsites) com legenda em português =====
(() => {
  const id = (window.TDS_CONFIG || {}).videoVimeo;
  if (!id) return;
  const box = document.querySelector('#video-embed');
  if (!box) return;
  const src = `https://player.vimeo.com/video/${id}?autoplay=1&muted=1&loop=1&autopause=0&texttrack=pt&title=0&byline=0&portrait=0&dnt=1`;
  box.innerHTML = `<iframe src="${src}" title="Vídeo de apresentação do curso" allow="autoplay; fullscreen; picture-in-picture" allowfullscreen loading="lazy"></iframe>`;
})();

// ===== Demonstração: no manual x no Excel =====
const tasks = [
  {
    badAsk: 'Descobrir o preço de cada modelo vendido',
    badAnswer: 'Abrir a tabela de preços, procurar modelo por modelo e copiar o valor. Se alguém inserir uma coluna, o PROCV passa a trazer o valor errado e ninguém percebe.',
    goodAsk: '<b>=PROCX(</b>[@Modelo]; tbVeiculos[Modelo]; tbVeiculos[Preço]; "Não encontrado"<b>)</b>',
    goodAnswer: '✓ Busca para a esquerda ou para a direita\n✓ Não quebra quando inserem colunas\n✓ Mensagem clara quando não encontra\n\nUma fórmula, a tabela inteira preenchida.'
  },
  {
    badAsk: 'Total de vendas por loja e por forma de pagamento',
    badAnswer: 'Filtrar loja por loja, somar na calculadora e montar a tabela à mão. No mês seguinte, fazer tudo de novo.',
    goodAsk: '<b>=PIVOTAR(</b>tbVendas[Loja]; tbVendas[Pagamento]; tbVendas[Valor]; SOMA<b>)</b>',
    goodAnswer: '✓ Tabela cruzada pronta numa fórmula só\n✓ Totais por linha e por coluna\n✓ Atualiza sozinha quando a base muda\n\nOu, se preferir, a mesma resposta numa tabela dinâmica.'
  },
  {
    badAsk: 'Relatório de vendas para a diretoria',
    badAnswer: 'Copiar números para outra aba, colar gráficos no e-mail e mandar um arquivo diferente para cada gerente. Cada versão com um número diferente.',
    goodAsk: '<b>Dashboard no Excel:</b> faturamento, ticket médio, ranking de vendedores e gráfico por modelo, tudo mudando com a loja escolhida.',
    goodAnswer: '✓ Indicadores e gráficos num painel só\n✓ Fórmulas protegidas contra alteração\n✓ Um link compartilhado, sempre atualizado\n\nTodo mundo olha o mesmo número.'
  }
];
function renderTask(n) {
  const t = tasks[n];
  document.querySelector('#bad-ask').textContent = t.badAsk;
  document.querySelector('#bad-answer').textContent = t.badAnswer;
  document.querySelector('#good-ask').innerHTML = t.goodAsk;
  document.querySelector('#good-answer').textContent = t.goodAnswer;
  document.querySelectorAll('[data-task]').forEach(b => {
    b.classList.toggle('selected', +b.dataset.task === n);
    b.setAttribute('aria-pressed', +b.dataset.task === n);
  });
}
document.querySelectorAll('[data-task]').forEach(b => b.addEventListener('click', () => renderTask(+b.dataset.task)));
renderTask(0);

// ===== Animação de entrada (respeita prefers-reduced-motion) =====
(() => {
  const preference = window.matchMedia('(prefers-reduced-motion: reduce)');
  if (preference.matches || !('IntersectionObserver' in window)) return;
  const targets = document.querySelectorAll('.project-head,.chat-demo,.project-results,.audience-intro,.cards>div,.curriculum-intro,.offer>div,.faq>div');
  const observer = new IntersectionObserver(entries => {
    entries.forEach(entry => {
      if (entry.isIntersecting) { entry.target.classList.remove('tds-pending'); entry.target.classList.add('tds-visible'); observer.unobserve(entry.target); }
    });
  }, { threshold: 0, rootMargin: '0px 0px -35px 0px' });
  targets.forEach(el => {
    if (el.getBoundingClientRect().top < window.innerHeight) return;
    el.classList.add('tds-reveal', 'tds-pending');
    observer.observe(el);
  });
})();

// ===== Destino da compra (centralizado no config.js) =====
(() => {
  const config = window.TDS_CONFIG;
  if (!config) return;
  let destination;
  try { destination = new URL(config.checkoutUrl, window.location.href); } catch { return; }
  if (!['https:', 'http:'].includes(destination.protocol)) return;
  document.querySelectorAll('.tds-purchase').forEach(link => { link.href = destination.href; });
})();
