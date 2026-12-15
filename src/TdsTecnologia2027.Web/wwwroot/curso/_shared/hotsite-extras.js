/* ===========================================================================
   TDS — melhorias compartilhadas dos hot sites.
   - Esconde o desconto "De R$ ... por".
   - Injeta a seção do professor (nome vem do banco via /api/hotsite/{slug};
     Excel é personagem de IA -> sem seção; sem instrutor -> Daniel Côrtes).
   - Injeta "2 aulas grátis" com player do Vimeo em modal (só as 2 primeiras
     aulas, que a API libera de propósito no campo aulasGratis).
   - Injeta o selo de garantia de 7 dias dentro do card de preço.
   Funciona nas duas famílias de hot site (tema escuro e tema claro).
   =========================================================================== */
(function () {
  if (window.__txeInit) return;
  window.__txeInit = true;

  function init() {
    var esc = function (s) {
      return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) {
        return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
      });
    };

    // --- slug do curso ---
    function getSlug() {
      var el = document.querySelector('[data-curso]');
      if (el && el.getAttribute('data-curso')) return el.getAttribute('data-curso');
      if (window.TDS_CONFIG && window.TDS_CONFIG.slug) return window.TDS_CONFIG.slug;
      var m = location.pathname.match(/\/curso\/([^\/]+)/);
      return m ? m[1] : '';
    }

    // --- tema (claro/escuro) pela luminância do fundo da página ---
    function isLight() {
      var c = (getComputedStyle(document.body).backgroundColor || '');
      var m = c.match(/\d+(\.\d+)?/g);
      if (!m) return false;
      var r = +m[0], g = +m[1], b = +m[2];
      return (0.299 * r + 0.587 * g + 0.114 * b) > 150;
    }
    var THEME = isLight() ? 'txe txe-light' : 'txe';

    // --- 1) remove o desconto "De R$ ... por" ---
    document.querySelectorAll('[data-tp="de"]').forEach(function (el) {
      var w = el.closest('[data-cd="blocoDe"], .price-was, small') || el;
      w.remove();
    });

    var SLUG = getSlug();

    // --- registry de instrutores ---
    var PROF = {
      'daniel côrtes': {
        foto: '/promo/professor-daniel.jpg',
        role: 'Empresário de tecnologia · Especialista em dados e programação · Professor oficial Microsoft',
        bio: 'Mais de <b>20 anos de experiência</b> em tecnologia. Empresário, especialista em dados e em programação e professor oficial Microsoft há muitos anos. Ensina passo a passo e direto ao ponto o que o mercado realmente usa.',
        badges: ['+20 anos de experiência', 'Professor oficial Microsoft', 'Dados & programação']
      },
      'james dias': {
        foto: '/promo/professor-james.jpg',
        role: 'Professor da TDS Tecnologia',
        bio: 'Professor da TDS Tecnologia, dedicado a ensinar tecnologia de forma prática e direta — aulas curtas e foco no que o mercado usa.',
        badges: ['Professor TDS Tecnologia']
      }
    };
    var SEM_PROF = { 'excel-avancado': 1 }; // Excel: personagem de IA -> sem seção de professor
    var norm = function (s) { return String(s || '').trim().toLowerCase(); };

    // --- busca os dados do curso e monta tudo ---
    fetch('/api/hotsite/' + encodeURIComponent(SLUG), { headers: { Accept: 'application/json' } })
      .then(function (r) { return r.ok ? r.json() : null; })
      .then(function (d) { if (d) build(d); })
      .catch(function () { /* silencioso: a página segue sem as melhorias dinâmicas */ });

    function anchorInsert(node) {
      var offer = document.querySelector('.price-card');
      var sec = offer ? offer.closest('section') : null;
      if (sec && sec.parentNode) sec.parentNode.insertBefore(node, sec);
      else (document.querySelector('main') || document.body).appendChild(node);
    }

    function build(d) {
      // ----- Professor -----
      if (!SEM_PROF[SLUG]) {
        var nome = (d.instrutor && d.instrutor.trim()) || 'Daniel Côrtes';
        var p = PROF[norm(nome)];
        if (!p) {
          if (d.instrutor && d.instrutor.trim()) {
            p = { foto: '', role: 'Professor da TDS Tecnologia', bio: '', badges: [] };
          } else {
            p = PROF['daniel côrtes']; nome = 'Daniel Côrtes';
          }
        }
        var sec = document.createElement('section');
        sec.id = 'professor';
        sec.className = 'txe-section ' + THEME;
        var foto = p.foto
          ? '<img class="txe-prof-photo" src="' + p.foto + '" alt="' + esc(nome) +
            ', professor da TDS Tecnologia" width="160" height="160" loading="lazy">'
          : '';
        var bio = p.bio ? '<p class="txe-prof-bio">' + p.bio + '</p>' : '';
        var badges = (p.badges && p.badges.length)
          ? '<div class="txe-prof-badges">' +
            p.badges.map(function (b) { return '<span>' + esc(b) + '</span>'; }).join('') + '</div>'
          : '';
        sec.innerHTML =
          '<div class="txe-wrap"><div class="txe-prof">' + foto +
          '<div><div class="txe-eyebrow">Quem te ensina</div>' +
          '<h2>' + esc(nome) + '</h2>' +
          '<p class="txe-prof-role">' + esc(p.role) + '</p>' +
          bio + badges +
          '</div></div></div>';
        anchorInsert(sec);
      }

      // ----- Aulas grátis -----
      var ag = d.aulasGratis || [];
      if (ag.length) {
        var fsec = document.createElement('section');
        fsec.id = 'aulas-gratis';
        fsec.className = 'txe-section ' + THEME;
        fsec.innerHTML =
          '<div class="txe-wrap"><div class="txe-fl-head">' +
          '<div class="txe-eyebrow">Aulas liberadas</div>' +
          '<h2>Experimente <span class="txe-fl-em">2 aulas grátis.</span></h2>' +
          '<p>Veja como são as aulas antes de decidir: a primeira e a segunda aula do curso, por nossa conta.</p></div>' +
          '<div class="txe-fl-cards">' +
          ag.map(function (a, i) {
            var src = 'https://player.vimeo.com/video/' + encodeURIComponent(a.vimeoId) +
              (a.vimeoHash ? ('?h=' + encodeURIComponent(a.vimeoHash)) : '');
            return '<button type="button" class="txe-fl-card" data-src="' + esc(src) +
              '" data-title="' + esc(a.titulo) + '">' +
              '<span class="txe-fl-play" aria-hidden="true">▶</span>' +
              '<span class="txe-fl-num">AULA ' + (i + 1) + ' · GRÁTIS</span>' +
              '<span class="txe-fl-title">' + esc(a.titulo) + '</span></button>';
          }).join('') +
          '</div></div>';
        anchorInsert(fsec);
        fsec.querySelectorAll('[data-src]').forEach(function (b) {
          b.addEventListener('click', function () { openModal(b.getAttribute('data-src'), b.getAttribute('data-title')); });
        });
      }

      // ----- Garantia 7 dias (dentro do card) -----
      var offer = document.querySelector('.price-card');
      if (offer) {
        var btn = offer.querySelector('.tds-purchase');
        var g = document.createElement('div');
        g.className = 'txe-guar ' + THEME;
        g.innerHTML =
          '<span class="txe-guar-seal" aria-hidden="true">7<small>DIAS</small></span>' +
          '<div><b>Garantia incondicional de 7 dias</b>' +
          '<span>Não curtiu? Devolvemos 100% do valor, sem burocracia.</span></div>';
        if (btn && btn.parentNode) btn.parentNode.insertBefore(g, btn.nextSibling);
        else offer.appendChild(g);
      }
    }

    // ----- Modal do player -----
    var modal;
    function ensureModal() {
      if (modal) return;
      modal = document.createElement('div');
      modal.className = 'txe-modal ' + THEME;
      modal.hidden = true;
      modal.innerHTML =
        '<div class="txe-modal-bd" data-close></div>' +
        '<div class="txe-modal-box" role="dialog" aria-modal="true" aria-label="Aula liberada">' +
        '<button class="txe-modal-close" data-close aria-label="Fechar">×</button>' +
        '<div class="txe-modal-title"></div><div class="txe-modal-player"></div></div>';
      document.body.appendChild(modal);
      modal.querySelectorAll('[data-close]').forEach(function (el) { el.addEventListener('click', closeModal); });
      document.addEventListener('keydown', function (e) { if (e.key === 'Escape') closeModal(); });
    }
    function openModal(src, title) {
      ensureModal();
      modal.querySelector('.txe-modal-title').textContent = title || '';
      var url = src + (src.indexOf('?') >= 0 ? '&' : '?') +
        'autoplay=1&texttrack=pt&title=0&byline=0&portrait=0&dnt=1';
      modal.querySelector('.txe-modal-player').innerHTML =
        '<iframe src="' + url + '" title="' + esc(title || 'Aula') +
        '" allow="autoplay; fullscreen; picture-in-picture" allowfullscreen></iframe>';
      modal.hidden = false;
      document.body.style.overflow = 'hidden';
    }
    function closeModal() {
      if (!modal) return;
      modal.hidden = true;
      modal.querySelector('.txe-modal-player').innerHTML = ''; // para o vídeo ao fechar
      document.body.style.overflow = '';
    }
  }

  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init);
  else init();
})();
