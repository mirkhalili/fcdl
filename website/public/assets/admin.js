(() => {
  'use strict';
  document.addEventListener('submit', event => {
    const form = event.target;
    if (!(form instanceof HTMLFormElement) || !form.dataset.confirm) return;
    if (!window.confirm(form.dataset.confirm)) event.preventDefault();
  });

  document.querySelectorAll('input[type="file"]').forEach(input => {
    input.addEventListener('change', () => {
      const label = input.closest('label');
      if (!label) return;
      const hint = label.querySelector('[data-file-name]');
      if (hint) hint.textContent = input.files?.[0]?.name || 'فایلی انتخاب نشده است';
    });
  });
})();
