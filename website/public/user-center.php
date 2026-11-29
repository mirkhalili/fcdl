<?php
declare(strict_types=1);

header('X-Content-Type-Options: nosniff');
header('Referrer-Policy: strict-origin-when-cross-origin');
header('X-Frame-Options: DENY');
header("Content-Security-Policy: default-src 'self'; img-src 'self' data:; style-src 'self'; script-src 'self'; font-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'; object-src 'none'");
header('Cache-Control: no-store');
require_once __DIR__ . '/_lib/site-layout.php';
?><!doctype html>
<html lang="fa" dir="rtl">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width,initial-scale=1">
  <meta name="theme-color" content="#F4F6FA">
  <meta name="description" content="مرکز کاربران Jacquard Studio؛ دریافت نسخه، راهنمای نصب و فعال‌سازی و آگاهی از محدودیت‌های خروجی.">
  <title>مرکز کاربران | Jacquard Studio</title>
  <link rel="icon" type="image/png" href="assets/jacquard-mark.png">
  <link rel="stylesheet" href="assets/style.css">
</head>
<body>
<div class="site-shell">
  <?php jacquard_site_header('users'); ?>
  <main class="user-page">
    <section class="page-intro" aria-labelledby="user-title">
      <span class="eyebrow">پشتیبانی و شروع کار</span>
      <h1 id="user-title">مرکز کاربران</h1>
      <p>دریافت برنامه، راهنمای نصب و نکات فعال‌سازی را از اینجا دنبال کنید. درخواست مجوز از داخل برنامه ثبت می‌شود؛ برای دریافت فایل نصب، حساب آنلاین لازم نیست.</p>
    </section>

    <section class="user-shortcuts" aria-label="دسترسی‌های سریع">
      <article class="user-shortcut">
        <span class="user-shortcut-icon"><img src="assets/icons/bitmap-import.svg" alt=""></span>
        <h2>دریافت نسخهٔ فعال</h2>
        <p>مشخصات آخرین فایل نصب منتشرشده در سایت را ببینید و دریافت کنید.</p>
        <a class="text-link" href="latest.php">رفتن به دانلود <span aria-hidden="true">←</span></a>
      </article>
      <article class="user-shortcut">
        <span class="user-shortcut-icon"><img src="assets/icons/design-record.svg" alt=""></span>
        <h2>نصب و آغاز کار</h2>
        <p>مراحل دریافت، بررسی مشخصات فایل، نصب برنامه و شروع استفاده را ببینید.</p>
        <a class="text-link" href="#installation">رفتن به راهنما <span aria-hidden="true">←</span></a>
      </article>
      <article class="user-shortcut">
        <span class="user-shortcut-icon"><img src="assets/icons/report.svg" alt=""></span>
        <h2>انتشارهای GitHub</h2>
        <p>نسخهٔ پایدار، پیش‌انتشارها و فایل‌های همراه را در صفحهٔ انتشار ببینید.</p>
        <a class="text-link" href="https://github.com/mirkhalili/fcdl/releases">مشاهدهٔ همهٔ انتشارها <span aria-hidden="true">↗</span></a>
      </article>
    </section>

    <section class="info-panel" id="installation" aria-labelledby="installation-title">
      <span class="eyebrow">شروع در چند گام</span>
      <h2 id="installation-title">دریافت و نصب برنامه</h2>
      <ol>
        <li>از <a class="text-link" href="latest.php">صفحهٔ آخرین نسخه</a> نسخهٔ فعال را دریافت کنید. نام فایل، شماره نسخه، اندازه و checksumهای MD5 و SHA-256 در صفحه نمایش داده می‌شوند.</li>
        <li>پس از پایان دریافت، می‌توانید MD5 یا SHA-256 فایل را با مقدار همان صفحه مقایسه کنید تا خرابی انتقال مشخص شود. چون هر دو از همین سایت می‌آیند، این بررسی امضای ناشر یا تأیید مستقل اصالت نیست.</li>
        <li>فایل نصب‌کنندهٔ ویندوز را اجرا کنید، مراحل نصب را دنبال کنید و سپس Jacquard Studio را از منوی Start باز کنید.</li>
        <li>اگر به مجوز نیاز دارید، توضیحات پنجرهٔ فعال‌سازی را بخوانید: استعلام مجوز و ثبت درخواست دو انتخاب جدا هستند و هرکدام رضایت مستقل می‌خواهند.</li>
      </ol>
    </section>

    <section class="info-panel" id="activation" aria-labelledby="activation-title">
      <span class="eyebrow">راهنمای فعال‌سازی</span>
      <h2 id="activation-title">برای شروع چه کار کنم؟</h2>
      <ol>
        <li>نسخهٔ موردنظر را از صفحهٔ دریافت نصب کنید و برنامه را باز کنید.</li>
        <li>در پنجرهٔ فعال‌سازی می‌توانید کد معتبر همین دستگاه را وارد کنید یا، در صورت نیاز، درخواست مجوز را از همان برنامه ثبت کنید.</li>
        <li>استعلام مجوز و ثبت درخواست دو رضایت جداگانه دارند؛ پیش از فعال‌کردن هر گزینه، توضیح همان پنجره را بخوانید.</li>
      </ol>
      <p class="account-note">مرکز کاربران فعلی برای دانلود و راهنمایی است؛ حساب جداگانه یا رمز کاربری برای دانلود تعریف نشده است. پنل مدیر در <a class="text-link" href="admin.php">نشانی ورود مدیر</a> قرار دارد و فقط برای مدیریت است.</p>
    </section>

    <section class="info-panel" id="limits" aria-labelledby="limits-title">
      <span class="eyebrow">راهنمای ایمن استفاده</span>
      <h2 id="limits-title">محدودیت‌هایی که باید بدانید</h2>
      <ul>
        <li>پیش‌نمایش پارچه تقریبی است و جای نمونه‌بافی یا کنترل روی دستگاه را نمی‌گیرد.</li>
        <li>برخی پروفایل‌ها و خروجی‌های ماشین آزمایشی‌اند؛ پسوند فایل به‌تنهایی سازگاری دستگاه را ثابت نمی‌کند.</li>
        <li>پیش از تولید، فرمت، قطبیت و تنظیمات را با مدل و نسخهٔ دقیق کنترلر خود جداگانه بررسی کنید.</li>
      </ul>
    </section>

    <section class="info-panel" aria-labelledby="faq-title">
      <span class="eyebrow">پرسش‌های رایج</span>
      <h2 id="faq-title">پاسخ کوتاه</h2>
      <details><summary>برای دانلود باید وارد حساب شوم؟</summary><p>خیر. نصب‌کننده از صفحهٔ عمومی آخرین نسخه دریافت می‌شود. ورود مدیر فقط برای مدیریت مجوزها و انتشار فایل است.</p></details>
      <details><summary>چرا برای درخواست مجوز، نام و شماره می‌خواهد؟</summary><p>این اطلاعات فقط هنگام ثبت درخواست جدید و پس از رضایت جداگانه در برنامه فرستاده می‌شوند. استعلام مجوز به اطلاعات تماس نیاز ندارد.</p></details>
      <details><summary>آیا هر خروجی مستقیماً برای تولید آماده است؟</summary><p>خیر. بعضی مسیرها آزمایشی هستند و باید روی دستگاه واقعی و با تنظیمات همان مدل بررسی شوند.</p></details>
    </section>
  </main>
  <?php jacquard_site_footer(); ?>
</div>
</body>
</html>
