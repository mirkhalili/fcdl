<?php
declare(strict_types=1);

function jacquard_site_header(string $active = 'home', bool $loggedIn = false, ?string $csrf = null): void
{
    $links = [
        'features' => ['./#features', 'امکانات'],
        'workflow' => ['./#workflow', 'روند کار'],
        'users' => ['user-center.php', 'مرکز کاربران'],
        'download' => ['latest.php', 'دریافت برنامه'],
    ];
    ?>
    <header class="site-header">
      <a class="brand" href="./" aria-label="Jacquard Studio، صفحهٔ اصلی">
        <img class="brand-mark" src="assets/jacquard-mark.svg" alt="" width="44" height="44">
        <span class="brand-copy"><strong>Jacquard Studio</strong><small>TEXTILE DESIGN STUDIO</small></span>
      </a>
      <nav class="site-nav" aria-label="راهبری اصلی">
        <?php foreach ($links as $key => [$href, $label]): ?>
          <a href="<?= htmlspecialchars($href, ENT_QUOTES | ENT_SUBSTITUTE, 'UTF-8') ?>"<?= $active === $key ? ' aria-current="page"' : '' ?>><?= htmlspecialchars($label, ENT_QUOTES | ENT_SUBSTITUTE, 'UTF-8') ?></a>
        <?php endforeach; ?>
      </nav>
      <div class="header-actions">
        <?php if ($loggedIn && is_string($csrf)): ?>
          <form method="post" class="header-logout">
            <input type="hidden" name="csrf" value="<?= htmlspecialchars($csrf, ENT_QUOTES | ENT_SUBSTITUTE, 'UTF-8') ?>">
            <input type="hidden" name="action" value="logout">
            <button type="submit" class="header-admin">خروج از مدیریت</button>
          </form>
        <?php else: ?>
          <a class="header-admin" href="admin.php">ورود مدیر</a>
        <?php endif; ?>
        <a class="button button-primary header-download" href="latest.php">دانلود <span aria-hidden="true">↓</span></a>
      </div>
    </header>
    <?php
}

function jacquard_site_footer(): void
{
    ?>
    <footer class="site-footer">
      <a class="brand footer-brand" href="./">
        <img class="brand-mark" src="assets/jacquard-mark.svg" alt="" width="36" height="36">
        <span class="brand-copy"><strong>Jacquard Studio</strong><small>DESIGNED FOR TEXTILE THINKERS</small></span>
      </a>
      <p>طرح، رنگ و بافت؛ در یک جریان کاری روشن و قابل بررسی.</p>
      <div class="footer-links"><a href="user-center.php">راهنمای کاربران</a><a href="https://github.com/mirkhalili/fcdl/releases/latest">انتشارهای GitHub</a><a href="admin.php">ورود مدیر</a></div>
      <span class="copyright">© <?= date('Y') ?> Jacquard Studio</span>
    </footer>
    <?php
}
