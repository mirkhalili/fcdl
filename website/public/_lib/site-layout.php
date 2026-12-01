<?php
declare(strict_types=1);

function jacquard_site_header(string $active = 'home', bool $loggedIn = false, ?string $csrf = null): void
{
    $links = [
        'features' => ['./#features', 'امکانات'],
        'modules' => ['modules.php', 'ماژول‌های برنامه'],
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

function jacquard_admin_menu(string $active, ?array $account): void
{
    if ($account === null) return;
    $role = (string)($account['role'] ?? 'editor');
    $links = [];
    if (in_array($role, ['owner','admin'], true)) {
        $links['devices'] = ['admin.php', 'دستگاه‌ها', '◈'];
        $links['customers'] = ['admin-customers.php', 'مشتریان و مجوزها', '◎'];
    }
    $links['content'] = ['admin-content.php', 'محتوای سایت', '▤'];
    if (in_array($role, ['owner','admin'], true)) $links['releases'] = ['releases.php', 'انتشار نسخه', '⇧'];
    if ($role === 'owner') $links['accounts'] = ['admin-users.php', 'کاربران پنل', '◎'];
    $roleNames = ['owner'=>'مالک سامانه','admin'=>'مدیر','editor'=>'ویراستار'];
    $displayName = (string)($account['display_name'] ?? 'مدیر');
    $initial = preg_match('/\\A./us', $displayName, $match) === 1 ? $match[0] : 'م';
    ?>
    <nav class="admin-menu" aria-label="منوی پنل مدیریت">
      <div class="admin-menu-links">
        <?php foreach ($links as $key => [$href, $label, $icon]): ?>
          <a href="<?= htmlspecialchars($href, ENT_QUOTES | ENT_SUBSTITUTE, 'UTF-8') ?>"<?= $active === $key ? ' aria-current="page"' : '' ?>><span aria-hidden="true"><?= htmlspecialchars($icon, ENT_QUOTES | ENT_SUBSTITUTE, 'UTF-8') ?></span><?= htmlspecialchars($label, ENT_QUOTES | ENT_SUBSTITUTE, 'UTF-8') ?></a>
        <?php endforeach; ?>
      </div>
      <div class="admin-menu-identity"><span class="admin-avatar" aria-hidden="true"><?= htmlspecialchars($initial, ENT_QUOTES | ENT_SUBSTITUTE, 'UTF-8') ?></span><span><strong><?= htmlspecialchars($displayName, ENT_QUOTES | ENT_SUBSTITUTE, 'UTF-8') ?></strong><small><?= htmlspecialchars($roleNames[$role] ?? 'مدیر', ENT_QUOTES | ENT_SUBSTITUTE, 'UTF-8') ?></small></span></div>
    </nav>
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
      <div class="footer-links"><a href="user-center.php">راهنمای کاربران</a><a href="modules.php">ماژول‌های برنامه</a><a href="https://github.com/mirkhalili/fcdl/releases/latest">انتشارهای GitHub</a><a href="admin.php">ورود مدیر</a></div>
      <span class="copyright">© <?= date('Y') ?> Jacquard Studio</span>
    </footer>
    <?php
}
