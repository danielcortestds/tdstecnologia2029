// ===== Hotsite dinâmico: Agentes de IA Sem Programar =====
// Os dados do curso (nome, descrições, carga horária, preços, módulos e aulas)
// vêm do Admin via /api/hotsite/{slug}. Mudou no Admin, a página acompanha.
// Se a API falhar, a página continua com os textos do HTML e a trilha abaixo.

const SLUG = (window.TDS_CONFIG && window.TDS_CONFIG.slug) || 'agentes-de-ia-sem-programar';

// Trilha de reserva (usada só se a API não responder).
const modulosReserva = [
  { titulo: 'O que é um agente de IA (sem mistério)', aulas: ['Boas-vindas: o que você vai construir', 'Chat, automação e agente: a diferença', 'As 4 peças de todo agente', 'Exemplos reais de agentes', 'Exercício: suas 3 tarefas que viram agente'] },
  { titulo: 'Preparando o Claude e o ChatGPT', aulas: ['O que você precisa para começar', 'Separando o curso no Gmail e na Agenda', 'Ligando Gmail, Agenda e Drive no Claude', 'Ligando o Gmail no ChatGPT', 'Permissões: o que o agente faz sozinho'] },
  { titulo: 'Projeto 1: o agente Bom Dia', aulas: ['A descrição de cargo do agente', 'No Claude: tarefa agendada todo dia às 7h', 'No ChatGPT: o mesmo agente', 'Comparando os dois resultados', 'Ver, pausar e editar o agente'] },
  { titulo: 'Projeto 2: o agente Vigia', aulas: ['O que vale a pena vigiar', 'No ChatGPT: "me avise só se mudar"', 'No Claude: vigia com regra clara', 'Recebendo os avisos'] },
  { titulo: 'Projeto 3: o agente Atendente', aulas: ['O plano do agente Atendente', 'No Claude: atendente de hora em hora', 'No ChatGPT: atendente que dispara a cada e-mail', 'Testando com e-mails de exemplo', 'Ajustando o tom e as regras', 'E no e-mail da empresa (Outlook / Microsoft 365)?'] },
  { titulo: 'Agente confiável e projeto final', aulas: ['Erros comuns e como corrigir', 'Segurança, LGPD e custos', 'Claude ou ChatGPT: quando usar cada um', 'Projeto final: o seu agente', '20 ideias de agentes e encerramento'] }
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
    const blocoDe = document.querySelector('[data-cd="blocoDe"]');
    if (blocoDe) {
      if (d.precoDeTexto) { blocoDe.style.display = ''; blocoDe.querySelector('[data-tp="de"]').textContent = d.precoDeTexto; }
      else blocoDe.style.display = 'none';
    }
  }
  const itemMaterial = document.querySelector('[data-cd="itemMaterial"]');
  if (itemMaterial && d.temMaterial === false) itemMaterial.style.display = 'none';
}

renderModulos(modulosReserva);
fetch(`/api/hotsite/${encodeURIComponent(SLUG)}`, { headers: { Accept: 'application/json' } })
  .then(r => (r.ok ? r.json() : null))
  .then(d => { if (d) aplicarDados(d); })
  .catch(() => { /* mantém o conteúdo do HTML */ });

// ===== Vídeo promocional: aparece sozinho quando o arquivo for publicado =====
(() => {
  const base = `/promo/${SLUG}`;
  fetch(`${base}.mp4`, { method: 'HEAD' })
    .then(r => {
      const tipo = r.headers.get('content-type') || '';
      if (!r.ok || !tipo.startsWith('video')) return;
      const box = document.querySelector('#video-embed');
      box.innerHTML = `<video muted loop autoplay playsinline preload="metadata" controls>
        <source src="${base}.mp4" type="video/mp4">
        <track kind="captions" srclang="pt-BR" label="Português" src="${base}.vtt" default>
      </video>`;
    })
    .catch(() => { /* mantém o aviso "Vídeo em breve" */ });
})();

// ===== Demonstração: no manual x com o agente =====
const tasks = [
  {
    badAsk: 'Começo do dia',
    badAnswer: 'Abrir a agenda, ler a caixa de entrada inteira para achar o que pede resposta e procurar as notícias do setor em vários sites. Meia hora antes de começar a trabalhar.',
    goodAsk: '<b>Agente Bom Dia:</b> todo dia às 7h, resuma os compromissos de hoje, aponte os e-mails que pedem resposta e traga 3 notícias do meu setor.',
    goodAnswer: '✓ Resumo pronto às 7h, em no máximo 15 linhas\n✓ Agenda, e-mails e notícias separados\n✓ Funciona com o computador desligado\n\nVocê só lê e decide por onde começar.'
  },
  {
    badAsk: 'Ficar de olho no preço do dólar (ou de um edital)',
    badAnswer: 'Entrar no mesmo site várias vezes por dia só para ver se alguma coisa mudou. Na maioria das vezes, nada mudou e você perdeu tempo.',
    goodAsk: '<b>Agente Vigia:</b> confira a cotação todo dia e só me avise se mudar mais de 1%, começando com a palavra ALERTA.',
    goodAnswer: '✓ Verifica sozinho, todo dia\n✓ Só avisa quando vale a pena\n✓ Mostra o valor antigo, o novo e a fonte\n\nSem novidade? Ele fica quieto.'
  },
  {
    badAsk: 'E-mails de clientes chegando o dia todo',
    badAnswer: 'Ler um por um, descobrir se é orçamento, dúvida ou reclamação, escrever cada resposta do zero e torcer para não esquecer nenhum.',
    goodAsk: '<b>Agente Atendente:</b> classifique cada e-mail novo como orçamento, dúvida ou reclamação e deixe um rascunho de resposta pronto. Nunca envie sozinho.',
    goodAnswer: '✓ E-mails classificados com etiqueta\n✓ Rascunho de resposta em cada conversa\n✓ Aviso no celular quando chega um novo\n\nO agente prepara, você revisa e envia.'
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
