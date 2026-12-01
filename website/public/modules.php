<?php
declare(strict_types=1);
header('X-Content-Type-Options: nosniff');
header('Referrer-Policy: strict-origin-when-cross-origin');
header('X-Frame-Options: DENY');
header("Content-Security-Policy: default-src 'self'; img-src 'self' data:; style-src 'self'; script-src 'self'; font-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'; object-src 'none'");
header('Cache-Control: no-cache');
require_once __DIR__.'/_lib/site-layout.php';
require_once __DIR__.'/_lib/content-store.php';
$modules=require __DIR__.'/_lib/module-catalog.php';
$escape=static fn(string $value): string=>htmlspecialchars($value,ENT_QUOTES|ENT_SUBSTITUTE,'UTF-8');
$groups=[];
foreach($modules as $module)$groups[$module['group']][]=$module;
$visibleCount=count(array_filter($modules,static fn(array $module):bool=>empty($module['legacy'])));
$contentBlocks=jacquard_published_site_content('modules');
?><!doctype html>
<html lang="fa" dir="rtl">
<head>
<meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="theme-color" content="#F4F6FA">
<meta name="description" content="راهنمای کامل ماژول‌های Jacquard Studio؛ ورودی‌ها، خروجی‌ها، روش کار، اتصال‌ها و محدودیت‌های هر ابزار.">
<title>ماژول‌های برنامه | Jacquard Studio</title>
<link rel="icon" type="image/png" href="assets/jacquard-mark.png"><link rel="stylesheet" href="assets/style.css"><script src="assets/modules.js" defer></script>
</head>
<body><div class="site-shell">
<?php jacquard_site_header('modules'); ?>
<main class="modules-page">
 <section class="modules-hero" aria-labelledby="modules-title">
  <div class="modules-hero-copy"><span class="eyebrow">راهنمای تعاملی محیط ماژولی</span><h1 id="modules-title">هر ابزار،<br><em>یک گام روشن.</em></h1><p>ماژول‌ها را از ورودی تصویر تا بافت، تحلیل، گزارش و خروجی دنبال کنید. هر کارت ورودی، خروجی، روش استفاده و نکته‌های مهم همان ابزار را توضیح می‌دهد.</p><div class="modules-hero-facts"><span><?= $visibleCount ?> ماژول قابل افزودن</span><span>۱ ماژول قدیمی فقط‌خواندنی</span><span>توضیحات فارسی و قابل جست‌وجو</span></div><a class="button button-primary" href="#module-catalog">رفتن به فهرست ماژول‌ها <span aria-hidden="true">↓</span></a></div>
  <figure class="module-hero-visual" aria-label="نمای شماتیک جریان تصویر، رنگ، بافت و بررسی">
   <div class="hero-weave-grid" aria-hidden="true"><?php for($i=0;$i<49;$i++):?><span></span><?php endfor;?></div>
   <div class="hero-route hero-route-one" aria-hidden="true"><i></i></div><div class="hero-route hero-route-two" aria-hidden="true"><i></i></div><div class="hero-route hero-route-three" aria-hidden="true"><i></i></div>
   <div class="hero-node hero-node-image"><img src="assets/icons/bitmap-import.svg" alt=""><span>ورودی تصویر</span></div>
   <div class="hero-node hero-node-color"><img src="assets/icons/color-management.svg" alt=""><span>مدیریت رنگ</span></div>
   <div class="hero-node hero-node-weave"><img src="assets/icons/weave-build.svg" alt=""><span>بافت‌ریزی</span></div>
   <div class="hero-node hero-node-report"><img src="assets/icons/report.svg" alt=""><span>گزارش و بررسی</span></div>
   <div class="hero-visual-note"><span class="hero-visual-pulse"></span> هر اتصال، یک مرحلهٔ قابل پیگیری</div>
  </figure>
 </section>

 <?php if($contentBlocks):?><section class="cms-public-section modules-extra-content" aria-labelledby="modules-extra-title"><div class="section-heading"><div><span class="eyebrow">یادداشت‌های استودیو</span><h2 id="modules-extra-title">توضیحات تکمیلی</h2></div><p>راهنماها و مطالبی که مدیران سایت به این صفحه افزوده‌اند.</p></div><div class="cms-public-grid"><?php foreach($contentBlocks as $block):?><article class="cms-public-card"><?php if($block['image_path']):?><img src="<?= $escape($block['image_path']) ?>" alt="<?= $escape($block['title']) ?>" loading="lazy"><?php endif;?><div><h3><?= $escape($block['title']) ?></h3><?php if($block['summary']!==''):?><p class="cms-public-summary"><?= $escape($block['summary']) ?></p><?php endif;?><p><?= nl2br($escape($block['body'])) ?></p><?php if($block['link_url']!==''):?><a class="text-link" href="<?= $escape($block['link_url']) ?>"><?= $escape($block['link_label'] ?: 'اطلاعات بیشتر') ?> <span aria-hidden="true">←</span></a><?php endif;?></div></article><?php endforeach;?></div></section><?php endif;?>

 <section class="module-flow-explainer" aria-labelledby="flow-explainer-title">
  <div><span class="eyebrow">روش استفاده</span><h2 id="flow-explainer-title">اتصال‌ها را با یک مسیر روشن بسازید.</h2><p>در گراف، خروجی هر گره به ورودی سازگار مرحلهٔ بعد وصل می‌شود. می‌توانید یک ابزار را انتخاب کنید و با اجرای همان گره، فقط شاخهٔ لازم را محاسبه کنید.</p></div>
  <ol><li><b>۱</b><span><strong>ورودی را انتخاب کنید</strong><small>تصویر، نقشهٔ آماده، بوم خالی یا سند برداری.</small></span></li><li><b>۲</b><span><strong>داده را آماده کنید</strong><small>ابعاد، رنگ، ناحیه، بافت و مشخصات ماشین را تنظیم کنید.</small></span></li><li><b>۳</b><span><strong>نتیجه را بازبینی کنید</strong><small>تحلیل، گزارش و پیش‌نمایش را پیش از ذخیره مرور کنید.</small></span></li><li><b>۴</b><span><strong>محدودیت را در نظر بگیرید</strong><small>خروجی ماشین نیازمند آزمون مستقل روی کنترلر واقعی است.</small></span></li></ol>
 </section>

 <section class="module-catalog section" id="module-catalog" aria-labelledby="catalog-title">
  <div class="section-heading"><div><span class="eyebrow">مرجع ماژول‌ها</span><h2 id="catalog-title">فهرست کامل ابزارهای برنامه</h2></div><p>برای فیلتر، یک گروه را برگزینید یا نام ماژول و ورودی/خروجی را جست‌وجو کنید.</p></div>
  <div class="module-toolbar"><label class="module-search"><span class="sr-only">جست‌وجوی ماژول‌ها</span><svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="10.8" cy="10.8" r="6.6"></circle><path d="m16 16 4.5 4.5"></path></svg><input type="search" data-module-search placeholder="مثلاً: رنگ، ماسک، فایل ماشین…" autocomplete="off"></label><div class="module-filter-list" role="group" aria-label="فیلتر گروه ماژول‌ها"><button class="module-filter is-active" type="button" data-module-filter="all" aria-pressed="true">همه <span><?= count($modules) ?></span></button><?php foreach($groups as $group=>$items):?><button class="module-filter" type="button" data-module-filter="<?= $escape($group) ?>" aria-pressed="false"><?= $escape($group) ?> <span><?= count($items) ?></span></button><?php endforeach;?></div><p class="module-count" data-module-count aria-live="polite">نمایش <?= count($modules) ?> ماژول از <?= count($modules) ?></p></div>
  <p class="module-empty" data-module-empty hidden>ماژولی با این جست‌وجو پیدا نشد؛ عبارت دیگری را امتحان کنید.</p>
  <?php foreach($groups as $group=>$items):?><section class="module-group" data-module-group="<?= $escape($group) ?>" aria-labelledby="group-<?= $escape(substr(hash('sha256',$group),0,10)) ?>"><header class="module-group-heading"><span class="module-group-mark" aria-hidden="true"></span><h3 id="group-<?= $escape(substr(hash('sha256',$group),0,10)) ?>"><?= $escape($group) ?></h3><span><?= count($items) ?> ابزار</span></header><div class="module-card-grid">
   <?php foreach($items as $module):$search=implode(' ',[$module['name'],$module['group'],$module['about'],$module['from'],$module['to'],$module['note'],implode(' ',$module['steps'])]);$flowName=empty($module['legacy'])?'جریان داده':'نتیجهٔ ذخیره‌شده';?>
    <article class="module-card<?= !empty($module['legacy'])?' is-legacy':'' ?>" data-module-card data-category="<?= $escape($module['group']) ?>" data-search="<?= $escape($search) ?>">
     <header class="module-card-heading"><span class="module-icon"><img src="assets/icons/<?= $escape($module['icon']) ?>" alt="" loading="lazy"></span><div><span class="module-card-category"><?= $escape($module['group']) ?></span><h4><?= $escape($module['name']) ?></h4></div><?php if(!empty($module['legacy'])):?><span class="module-status legacy">قدیمی</span><?php else:?><span class="module-status">فعال</span><?php endif;?></header>
     <figure class="module-process" data-demo="<?= $escape($module['key']) ?>" aria-label="<?= $escape($flowName.': '.$module['from'].'، '.$module['name'].'، '.$module['to']) ?>">
      <div class="process-station"><span class="process-sample sample-<?= $escape($module['key']) ?>" aria-hidden="true"><i></i><i></i><i></i><i></i></span><small><?= $escape($module['from']) ?></small></div>
      <div class="process-wire" aria-hidden="true"><span></span></div>
      <div class="process-core"><img src="assets/icons/<?= $escape($module['icon']) ?>" alt=""><small>ماژول</small></div>
      <div class="process-wire" aria-hidden="true"><span></span></div>
      <div class="process-station process-result"><span class="process-sample sample-result" aria-hidden="true"><i></i><i></i><i></i><i></i></span><small><?= $escape($module['to']) ?></small></div>
     </figure>
     <p class="module-about"><?= $escape($module['about']) ?></p>
     <div class="module-ports"><div><span>ورودی</span><strong><?= $escape($module['from']) ?></strong></div><div><span>خروجی</span><strong><?= $escape($module['to']) ?></strong></div></div>
     <div class="module-how"><h5>روش کار</h5><ol><?php foreach($module['steps'] as $step):?><li><?= $escape($step) ?></li><?php endforeach;?></ol></div>
     <aside class="module-caution"><span aria-hidden="true">i</span><p><?= $escape($module['note']) ?></p></aside>
    </article>
   <?php endforeach;?>
  </div></section><?php endforeach;?>
  <div class="module-safety-note"><img src="assets/icons/warnings.svg" alt=""><p><strong>ملاحظهٔ مهم:</strong> تحلیل و تصویرسازی برنامه برای طراحی و بازبینی‌اند، نه گواه سازگاری صنعتی. خروجی فایل ماشین، نگاشت قلاب، قطبیت و نمونهٔ بافت را با مستندات کنترلر و متخصص دستگاه تأیید کنید.</p></div>
 </section>
</main>
<?php jacquard_site_footer(); ?>
</div></body></html>
