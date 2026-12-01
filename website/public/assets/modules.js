(() => {
  'use strict';
  const page = document.querySelector('.module-catalog');
  if (!page) return;

  const cards = [...page.querySelectorAll('[data-module-card]')];
  const groups = [...page.querySelectorAll('[data-module-group]')];
  const buttons = [...page.querySelectorAll('[data-module-filter]')];
  const search = page.querySelector('[data-module-search]');
  const counter = page.querySelector('[data-module-count]');
  const empty = page.querySelector('[data-module-empty]');
  if (!cards.length || !buttons.length || !search || !counter || !empty) return;

  let activeGroup = 'all';
  const normalize = value => (value || '').toLocaleLowerCase('fa-IR').replace(/[يى]/g, 'ی').replace(/ك/g, 'ک').trim();

  function update() {
    const term = normalize(search.value);
    let visible = 0;
    cards.forEach(card => {
      const matchesGroup = activeGroup === 'all' || card.dataset.category === activeGroup;
      const matchesText = !term || normalize(card.dataset.search).includes(term);
      const show = matchesGroup && matchesText;
      card.hidden = !show;
      if (show) visible += 1;
    });
    groups.forEach(group => {
      group.hidden = !group.querySelector('[data-module-card]:not([hidden])');
    });
    empty.hidden = visible !== 0;
    counter.textContent = `نمایش ${visible} ماژول از ${cards.length}`;
  }

  buttons.forEach(button => button.addEventListener('click', () => {
    activeGroup = button.dataset.moduleFilter || 'all';
    buttons.forEach(item => {
      const active = item === button;
      item.classList.toggle('is-active', active);
      item.setAttribute('aria-pressed', active ? 'true' : 'false');
    });
    update();
  }));
  search.addEventListener('input', update);
  update();
})();
