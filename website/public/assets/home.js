(() => {
  'use strict';

  const carousel = document.querySelector('[data-carousel]');
  if (!carousel) return;

  const slides = [...carousel.querySelectorAll('[data-carousel-slide]')];
  const dots = [...carousel.querySelectorAll('[data-carousel-dot]')];
  const previous = carousel.querySelector('[data-carousel-prev]');
  const next = carousel.querySelector('[data-carousel-next]');
  const toggle = carousel.querySelector('[data-carousel-toggle]');
  const status = carousel.querySelector('[data-carousel-status]');
  if (slides.length < 2 || dots.length !== slides.length || !previous || !next || !toggle) return;

  const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
  let current = 0;
  let timer = 0;
  let paused = reducedMotion.matches;
  let temporarilyPaused = false;

  function update(index, announce = false) {
    current = (index + slides.length) % slides.length;
    slides.forEach((slide, item) => {
      const active = item === current;
      slide.classList.toggle('is-active', active);
      slide.setAttribute('aria-hidden', active ? 'false' : 'true');
    });
    dots.forEach((dot, item) => dot.setAttribute('aria-pressed', item === current ? 'true' : 'false'));
    if (announce && status) status.textContent = `بنر ${current + 1} از ${slides.length}`;
  }

  function stopTimer() {
    if (timer) window.clearInterval(timer);
    timer = 0;
  }

  function syncToggle() {
    const motionReduced = reducedMotion.matches;
    toggle.disabled = motionReduced;
    toggle.setAttribute('aria-pressed', paused || motionReduced ? 'true' : 'false');
    toggle.textContent = motionReduced ? 'حرکت خودکار خاموش است' : paused ? 'ادامهٔ چرخش' : 'توقف چرخش';
  }

  function startTimer() {
    stopTimer();
    if (paused || temporarilyPaused || reducedMotion.matches || document.hidden) return;
    timer = window.setInterval(() => update(current + 1), 7000);
  }

  previous.addEventListener('click', () => { update(current - 1, true); startTimer(); });
  next.addEventListener('click', () => { update(current + 1, true); startTimer(); });
  dots.forEach((dot, index) => dot.addEventListener('click', () => { update(index, true); startTimer(); }));
  toggle.addEventListener('click', () => {
    paused = !paused;
    syncToggle();
    startTimer();
  });

  carousel.addEventListener('mouseenter', () => { temporarilyPaused = true; stopTimer(); });
  carousel.addEventListener('mouseleave', () => { temporarilyPaused = false; startTimer(); });
  carousel.addEventListener('focusin', () => { temporarilyPaused = true; stopTimer(); });
  carousel.addEventListener('focusout', event => {
    if (!carousel.contains(event.relatedTarget)) {
      temporarilyPaused = false;
      startTimer();
    }
  });
  document.addEventListener('visibilitychange', startTimer);
  reducedMotion.addEventListener?.('change', event => {
    if (event.matches) paused = true;
    syncToggle();
    startTimer();
  });

  syncToggle();
  startTimer();
})();
