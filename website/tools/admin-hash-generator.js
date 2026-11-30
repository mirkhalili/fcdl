(() => {
  'use strict';

  const form = document.getElementById('hash-form');
  const first = document.getElementById('password');
  const second = document.getElementById('confirm-password');
  const output = document.getElementById('hash-output');
  const button = document.getElementById('generate');
  const status = document.getElementById('status');

  function message(text, state) {
    status.textContent = text;
    status.dataset.state = state;
  }

  form.addEventListener('submit', event => {
    event.preventDefault();
    output.value = '';
    const password = first.value;
    const characters = Array.from(password).length;
    const bytes = new TextEncoder().encode(password).length;
    if (characters < 14 || bytes > 72) {
      message('رمز باید دست‌کم ۱۴ نویسه و حداکثر ۷۲ بایت UTF-8 باشد.', 'error');
      return;
    }
    if (password !== second.value) {
      message('دو بار واردشده یکسان نیستند.', 'error');
      return;
    }
    if (!window.crypto || typeof window.crypto.getRandomValues !== 'function') {
      message('مرورگر منبع تصادفی امن ندارد؛ از مرورگر به‌روز دیگری استفاده کنید.', 'error');
      return;
    }
    const bcrypt = window.dcodeIO && window.dcodeIO.bcrypt;
    if (!bcrypt || typeof bcrypt.hash !== 'function') {
      message('کتابخانهٔ آفلاین کنار این فایل پیدا نشد؛ کل پوشهٔ tools را استخراج کنید.', 'error');
      return;
    }

    button.disabled = true;
    message('در حال ساخت hash روی همین دستگاه…', '');
    bcrypt.hash(password, 12, (error, hash) => {
      button.disabled = false;
      if (error || typeof hash !== 'string' || !hash.startsWith('$2a$')) {
        message('ساخت hash انجام نشد؛ فایل را دوباره از بستهٔ اصلی استخراج کنید.', 'error');
        return;
      }
      // PHP's password_verify accepts the equivalent $2y$ bcrypt prefix.
      output.value = '$2y$' + hash.slice(4);
      first.value = '';
      second.value = '';
      message('آماده شد. فقط این hash را در admin_hash تنظیمات خصوصی جایگزین کنید.', 'success');
      output.focus();
      output.select();
    });
  });

  document.getElementById('copy-hash').addEventListener('click', async () => {
    if (!output.value) {
      message('ابتدا hash را بسازید.', 'error');
      return;
    }
    output.focus();
    output.select();
    try {
      await navigator.clipboard.writeText(output.value);
      message('Hash کپی شد؛ آن را فقط در config خصوصی قرار دهید.', 'success');
    } catch {
      message('Hash انتخاب شد؛ برای کپی از Ctrl+C یا ⌘C استفاده کنید.', 'success');
    }
  });
})();
