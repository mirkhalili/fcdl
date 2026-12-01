<?php
declare(strict_types=1);

header('X-Content-Type-Options: nosniff');
header('Referrer-Policy: strict-origin-when-cross-origin');
header('X-Frame-Options: DENY');
header("Content-Security-Policy: default-src 'self'; img-src 'self' data:; style-src 'self'; script-src 'self'; font-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'; object-src 'none'");
header('Cache-Control: no-cache');
require_once __DIR__ . '/_lib/site-layout.php';
require_once __DIR__ . '/_lib/content-store.php';
$homeContentBlocks=jacquard_published_site_content('home');
$escape=static fn(?string $value):string=>htmlspecialchars($value??'',ENT_QUOTES|ENT_SUBSTITUTE,'UTF-8');
?><!doctype html>
<html lang="fa" dir="rtl">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width,initial-scale=1">
  <meta name="theme-color" content="#F4F6FA">
  <meta name="description" content="Jacquard Studio؛ محیط ویندوزی فارسی برای آماده‌سازی طرح، مدیریت رنگ و بافت، تحلیل و پیش‌نمایش پارچه.">
  <title>Jacquard Studio | طراحی و آماده‌سازی ژاکارد</title>
  <link rel="icon" type="image/png" href="assets/jacquard-mark.png">
  <link rel="stylesheet" href="assets/style.css">
  <script src="assets/home.js" defer></script>
</head>
<body>
<div class="site-shell">
  <?php jacquard_site_header('home'); ?>
  <main>
    <section class="hero" aria-labelledby="hero-title">
      <div class="hero-copy">
        <span class="eyebrow"><span class="eyebrow-mark" aria-hidden="true"></span> فضای طراحی پارچه، با منطق ژاکارد</span>
        <h1 id="hero-title">از تصویر و رنگ،<br><em>تا نقشهٔ بافت.</em></h1>
        <p>طرح را وارد کنید، رنگ و بافت را آماده کنید و مسیر کارتان را مرحله‌به‌مرحله بررسی کنید؛ در یک محیط فارسی با ابزارهای طراحی و پیش‌نمایش یکپارچه.</p>
        <div class="hero-actions">
          <a class="button button-primary" href="latest.php">دریافت آخرین نسخه <span aria-hidden="true">↓</span></a>
          <a class="button button-secondary" href="#features">دیدن امکانات <span aria-hidden="true">↙</span></a>
        </div>
        <div class="hero-facts" aria-label="ویژگی‌های محیط">
          <span><i aria-hidden="true">✓</i> رابط فارسی و راست‌چین</span>
          <span><i aria-hidden="true">✓</i> ابزارهای ماژولار</span>
          <span><i aria-hidden="true">✓</i> پروژه‌های قابل ذخیره</span>
        </div>
      </div>

      <section class="promo-carousel" data-carousel aria-label="بنرهای معرفی امکانات Jacquard Studio" aria-roledescription="اسلایدشو">
        <div class="promo-slides">
          <article class="promo-slide is-active" data-carousel-slide aria-hidden="false" aria-label="۱ از ۳">
            <img class="promo-image" src="assets/banners/jacquard-weave-banner.jpg" alt="ماشین بافندگی مدرن با تارهای آبی و عاجی و نقشهٔ هندسی">
            <div class="promo-copy">
              <span class="promo-kicker">01 &nbsp; / &nbsp; آماده‌سازی طرح</span>
              <h2>یک ایده،<br>چند مرحله تا بافت.</h2>
              <p>تصویر را وارد کنید، ابعاد و پالت را سامان دهید و مراحل را به هم وصل کنید.</p>
              <a class="promo-link" href="#workflow">مرور روند طراحی <span aria-hidden="true">←</span></a>
            </div>
          </article>
          <article class="promo-slide" data-carousel-slide aria-hidden="true" aria-label="۲ از ۳">
            <img class="promo-image" src="assets/banners/vector-design-banner.jpg" alt="نمای مفهومی از طراحی برداری نقش پارچه روی بوم روشن">
            <div class="promo-copy">
              <span class="promo-kicker">02 &nbsp; / &nbsp; طراحی برداری</span>
              <h2>نقش را<br>با دقت ویرایش کنید.</h2>
              <p>گره‌ها، منحنی‌های بزیه و لایه‌ها را در استودیوی طراحی SVG کنترل کنید.</p>
              <a class="promo-link" href="#features">امکانات طراحی برداری <span aria-hidden="true">←</span></a>
            </div>
          </article>
          <article class="promo-slide" data-carousel-slide aria-hidden="true" aria-label="۳ از ۳">
            <img class="promo-image" src="assets/banners/fabric-simulation-banner.jpg" alt="بافت ژاکارد آبی و سرمه‌ای با جزئیات نخ و تار و پود">
            <div class="promo-copy">
              <span class="promo-kicker">03 &nbsp; / &nbsp; پیش‌نمایش و بررسی</span>
              <h2>پیش از خروجی،<br>بافت را ببینید.</h2>
              <p>نمای تقریبی پارچه و گزارش مراحل را بررسی کنید؛ خروجی ماشین همچنان نیاز به آزمون مستقل دارد.</p>
              <a class="promo-link" href="#careful">محدودیت‌های خروجی <span aria-hidden="true">←</span></a>
            </div>
          </article>
        </div>
        <div class="carousel-bar">
          <div class="carousel-dots" role="group" aria-label="انتخاب بنر">
            <button type="button" data-carousel-dot="0" aria-label="نمایش بنر ۱" aria-pressed="true"><span></span></button>
            <button type="button" data-carousel-dot="1" aria-label="نمایش بنر ۲" aria-pressed="false"><span></span></button>
            <button type="button" data-carousel-dot="2" aria-label="نمایش بنر ۳" aria-pressed="false"><span></span></button>
          </div>
          <div class="carousel-buttons">
            <button type="button" data-carousel-prev aria-label="بنر قبلی">→</button>
            <button type="button" data-carousel-next aria-label="بنر بعدی">←</button>
            <button type="button" class="carousel-toggle" data-carousel-toggle aria-pressed="false">توقف چرخش</button>
          </div>
        </div>
        <p class="sr-only" data-carousel-status aria-live="polite">بنر ۱ از ۳</p>
      </section>
    </section>

    <section class="section feature-section" id="features" aria-labelledby="features-title">
      <div class="section-heading">
        <div><span class="eyebrow">ابزارهایی برای جریان کار</span><h2 id="features-title">هر مرحله، جای خودش.</h2></div>
        <p>به‌جای یک مسیر اجباری، ابزارهای مرتبط را انتخاب کنید و ترکیب دلخواهتان را بسازید.</p>
      </div>
      <div class="feature-grid">
        <article class="feature-card">
          <div class="feature-card-top"><span class="feature-icon"><img src="assets/icons/bitmap-import.svg" alt=""></span><span class="feature-number">01</span></div>
          <h3>ورود و آماده‌سازی تصویر</h3>
          <p>تصویر را وارد کنید، اندازه و قاب را تنظیم کنید و پالت رنگ را برای مراحل بعد آماده سازید.</p>
          <span class="feature-tags">واردکردن · برش · تغییر اندازه</span>
        </article>
        <article class="feature-card">
          <div class="feature-card-top"><span class="feature-icon"><img src="assets/icons/vector-editor.svg" alt=""></span><span class="feature-number">02</span></div>
          <h3>طراحی برداری</h3>
          <p>در استودیوی مستقل، شکل‌ها، لایه‌ها و منحنی‌های بزیه را ویرایش و طرح را به SVG یا PNG صادر کنید.</p>
          <span class="feature-tags">گره‌ها · منحنی‌ها · لایه‌ها</span>
        </article>
        <article class="feature-card">
          <div class="feature-card-top"><span class="feature-icon"><img src="assets/icons/weave-library.svg" alt=""></span><span class="feature-number">03</span></div>
          <h3>کتابخانه و تخصیص بافت</h3>
          <p>بافت‌ها را انتخاب یا بسازید و آن‌ها را به رنگ‌های پالت اختصاص دهید؛ مجموعهٔ انتخابی همراه پروژه می‌ماند.</p>
          <span class="feature-tags">بانک بافت · پالت · نقشه</span>
        </article>
        <article class="feature-card">
          <div class="feature-card-top"><span class="feature-icon"><img src="assets/icons/connect.svg" alt=""></span><span class="feature-number">04</span></div>
          <h3>محیط ماژولار</h3>
          <p>ورودی‌ها، ابزارهای آماده‌سازی و تحلیل را با اتصال‌های دیداری کنار هم بچینید و پروژه را ذخیره کنید.</p>
          <span class="feature-tags">اتصال مرحله‌ها · پروژه</span>
        </article>
        <article class="feature-card">
          <div class="feature-card-top"><span class="feature-icon"><img src="assets/icons/quality-control.svg" alt=""></span><span class="feature-number">05</span></div>
          <h3>تحلیل و کنترل طرح</h3>
          <p>شناوری، پودگذاری، کناره، اختلاف تصویرها و شاخص‌های نسبی کشش را بررسی و گزارش کنید.</p>
          <span class="feature-tags">تحلیل · مقایسه · گزارش</span>
        </article>
        <article class="feature-card">
          <div class="feature-card-top"><span class="feature-icon"><img src="assets/icons/fabric-simulation.svg" alt=""></span><span class="feature-number">06</span></div>
          <h3>پیش‌نمایش پارچه</h3>
          <p>نمای تقریبی پارچه و نخ را برای بازبینی بصری ببینید؛ این شبیه‌سازی فایل ماشین را تغییر نمی‌دهد.</p>
          <span class="feature-tags">نمای پارچه · خروجی تصویری</span>
        </article>
      </div>
      <a class="feature-catalog-link" href="modules.php"><span class="feature-catalog-icon" aria-hidden="true">↙</span><span><strong>آشنایی کامل با ماژول‌ها</strong><small>ورودی، خروجی، مراحل استفاده و محدودیت هر ابزار را ببینید.</small></span><span class="feature-catalog-arrow" aria-hidden="true">←</span></a>
    </section>

    <section class="workflow-section" id="workflow" aria-labelledby="workflow-title">
      <div class="workflow-intro">
        <span class="eyebrow">از ورودی تا بازبینی</span>
        <h2 id="workflow-title">یک جریان کار،<br>متناسب با طرح شما.</h2>
        <p>ماژول‌ها را به ترتیب نیازتان وصل کنید؛ نتیجهٔ هر مرحله را ببینید و پیش از ادامه تنظیمات را بازبینی کنید.</p>
        <a class="button button-secondary" href="user-center.php">راهنمای شروع <span aria-hidden="true">↙</span></a>
      </div>
      <ol class="workflow-steps">
        <li><span class="step-icon"><img src="assets/icons/bitmap-import.svg" alt=""></span><div><strong>۱. واردکردن طرح</strong><p>تصویر یا منبع برداری سازگار را باز کنید.</p></div></li>
        <li><span class="step-icon"><img src="assets/icons/color-management.svg" alt=""></span><div><strong>۲. آماده‌سازی رنگ و بافت</strong><p>اندازه، پالت، کتابخانه و تخصیص بافت را سامان دهید.</p></div></li>
        <li><span class="step-icon"><img src="assets/icons/tension-analysis.svg" alt=""></span><div><strong>۳. تحلیل و پیش‌نمایش</strong><p>کناره، فلوت، پودگذاری و نمای تقریبی پارچه را بررسی کنید.</p></div></li>
        <li><span class="step-icon"><img src="assets/icons/report.svg" alt=""></span><div><strong>۴. گزارش و بازبینی نهایی</strong><p>گزارش بگیرید و هر خروجی ماشین را جداگانه روی دستگاه تأیید کنید.</p></div></li>
      </ol>
    </section>

    <?php if ($homeContentBlocks): ?>
    <section class="cms-public-section section" aria-labelledby="home-content-title"><div class="section-heading"><div><span class="eyebrow">از مدیران استودیو</span><h2 id="home-content-title">یادداشت‌ها و مطالب تازه</h2></div><p>راهنماها و به‌روزرسانی‌های منتشرشده برای کاربران.</p></div><div class="cms-public-grid">
      <?php foreach ($homeContentBlocks as $block): ?>
      <article class="cms-public-card"><?php if ($block['image_path']): ?><img src="<?= $escape($block['image_path']) ?>" alt="<?= $escape($block['title']) ?>" loading="lazy"><?php endif; ?><div><h3><?= $escape($block['title']) ?></h3><?php if ($block['summary'] !== ''): ?><p class="cms-public-summary"><?= $escape($block['summary']) ?></p><?php endif; ?><p><?= nl2br($escape($block['body'])) ?></p><?php if ($block['link_url'] !== ''): ?><a class="text-link" href="<?= $escape($block['link_url']) ?>"><?= $escape($block['link_label'] ?: 'اطلاعات بیشتر') ?> <span aria-hidden="true">←</span></a><?php endif; ?></div></article>
      <?php endforeach; ?>
    </div></section>
    <?php endif; ?>

    <section class="user-section section" id="users" aria-labelledby="users-title">
      <div class="user-panel-art" aria-hidden="true">
        <img src="assets/icons/design-record.svg" alt="">
        <span class="user-panel-orbit orbit-one"></span><span class="user-panel-orbit orbit-two"></span>
      </div>
      <div class="user-panel-copy">
        <span class="eyebrow">برای استفادهٔ روزمره</span>
        <h2 id="users-title">مرکز کاربران</h2>
        <p>دریافت نسخه، راهنمای نصب و مراحل فعال‌سازی را در یک بخش پیدا کنید. درخواست مجوز از داخل برنامه ثبت می‌شود و ارسال اطلاعات به رضایت شما نیاز دارد.</p>
        <div class="user-panel-actions">
          <a class="button button-primary" href="user-center.php">رفتن به مرکز کاربران <span aria-hidden="true">←</span></a>
          <a class="text-link" href="latest.php">صفحهٔ آخرین دانلود</a>
        </div>
      </div>
    </section>

    <section class="careful-section" id="careful" aria-labelledby="careful-title">
      <span class="careful-icon"><img src="assets/icons/warnings.svg" alt=""></span>
      <div><span class="eyebrow">شفافیت دربارهٔ خروجی‌ها</span><h2 id="careful-title">پیش‌نمایش، جای آزمون دستگاه را نمی‌گیرد.</h2><p>برخی پروفایل‌های ماشین آزمایشی‌اند. خروجی JC5/JC6، قطبیت فرمان‌ها و سازگاری با مدل کنترلر باید روی دستگاه واقعی و پیش از تولید مستقل بررسی شود.</p></div>
      <a class="text-link" href="user-center.php#limits">خواندن محدودیت‌ها <span aria-hidden="true">←</span></a>
    </section>

    <section class="download-section" id="download" aria-labelledby="download-title">
      <div class="download-copy"><span class="eyebrow">شروع کنید</span><h2 id="download-title">نسخهٔ مناسب را دریافت کنید.</h2><p>مشخصات نسخه و فایل نصب را پیش از دریافت ببینید. نشانی زیر شمارهٔ نسخهٔ ثابت ندارد و همیشه به صفحهٔ نسخهٔ فعال همین سایت هدایت می‌شود.</p><p class="permalink-note">نشانی پایدار سایت: <a href="latest.php"><code dir="ltr">latest.php</code></a></p></div>
      <div class="download-actions">
        <a class="button button-primary" href="latest.php">آخرین نسخهٔ سایت <span aria-hidden="true">↓</span></a>
        <a class="button button-secondary" href="https://github.com/mirkhalili/fcdl/releases/latest">آخرین انتشار پایدار در GitHub <span aria-hidden="true">↗</span></a>
      </div>
    </section>
  </main>
  <?php jacquard_site_footer(); ?>
</div>
</body>
</html>
