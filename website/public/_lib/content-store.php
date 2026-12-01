<?php
declare(strict_types=1);

function jacquard_site_content_pages(): array
{
    return ['home'=>'صفحهٔ اصلی','modules'=>'ماژول‌های برنامه'];
}

function jacquard_valid_site_content_link(string $url): bool
{
    if ($url === '') return true;
    if (strlen($url) > 512 || preg_match('/[\x00-\x20\x7f\\\\]/', $url)) return false;
    if (str_starts_with($url, '#')) return preg_match('/\A#[A-Za-z0-9_.:-]{1,120}\z/D', $url) === 1;
    if (str_starts_with($url, '/') && !str_starts_with($url, '//')) return parse_url($url, PHP_URL_HOST) === null;
    $parts = parse_url($url);
    if (is_array($parts) && isset($parts['scheme'])) {
        return strtolower((string)$parts['scheme']) === 'https' && !empty($parts['host']) && !isset($parts['user']) && !isset($parts['pass']);
    }
    return preg_match('/\A[A-Za-z0-9][A-Za-z0-9._~\/-]*(?:\?[A-Za-z0-9._~!$&\'()*+,;=:@%\/-]*)?\z/D', $url) === 1;
}

function jacquard_site_content_image_url(?string $path): ?string
{
    if (!is_string($path) || preg_match('~\Aassets/content/[a-f0-9]{32}\.(?:png|jpg|webp)\z~iD', $path) !== 1) return null;
    return $path;
}

/** Public pages keep their static fallback if the optional content database is unavailable. */
function jacquard_site_content_database(): ?PDO
{
    static $attempted = false;
    static $connection = null;
    if ($attempted) return $connection;
    $attempted = true;
    $configPath = getenv('JACQUARD_CONFIG') ?: dirname(__DIR__, 3) . '/jacquard-private/config.php';
    if (!is_string($configPath) || !is_file($configPath) || !is_readable($configPath)) return null;
    try {
        $config = require $configPath;
        if (!is_array($config) || empty($config['db_dsn']) || empty($config['db_user'])) return null;
        $connection = new PDO((string)$config['db_dsn'], (string)$config['db_user'], (string)($config['db_password'] ?? ''), [PDO::ATTR_ERRMODE=>PDO::ERRMODE_EXCEPTION,PDO::ATTR_EMULATE_PREPARES=>false]);
        return $connection;
    } catch (Throwable $e) {
        error_log('Jacquard public content database unavailable');
        return null;
    }
}

function jacquard_published_site_content(string $page): array
{
    if (!array_key_exists($page, jacquard_site_content_pages())) return [];
    $db = jacquard_site_content_database();
    if (!$db) return [];
    try {
        $stmt = $db->prepare('SELECT id,page_key,title,summary,body,image_path,link_label,link_url,sort_order FROM site_content WHERE page_key=? AND is_published=1 ORDER BY sort_order ASC,id ASC LIMIT 60');
        $stmt->execute([$page]);
        $rows = $stmt->fetchAll(PDO::FETCH_ASSOC);
        foreach ($rows as &$row) {
            $row['id'] = (int)$row['id'];
            $row['image_path'] = jacquard_site_content_image_url(is_string($row['image_path'] ?? null) ? $row['image_path'] : null);
            $row['link_url'] = is_string($row['link_url'] ?? null) && jacquard_valid_site_content_link($row['link_url']) ? $row['link_url'] : '';
        }
        unset($row);
        return $rows;
    } catch (Throwable $e) {
        error_log('Jacquard public content query unavailable');
        return [];
    }
}

/** Returns null when no file was selected; throws for any invalid or failed upload. */
function jacquard_store_site_content_image(array $file): ?string
{
    $error = $file['error'] ?? UPLOAD_ERR_NO_FILE;
    if ($error === UPLOAD_ERR_NO_FILE) return null;
    if ($error !== UPLOAD_ERR_OK || !isset($file['tmp_name'],$file['size']) || !is_string($file['tmp_name']) || !is_int($file['size']) || !is_uploaded_file($file['tmp_name'])) throw new RuntimeException('بارگذاری تصویر کامل نشد.');
    if ($file['size'] < 1 || $file['size'] > 5 * 1024 * 1024) throw new RuntimeException('اندازهٔ تصویر باید حداکثر ۵ مگابایت باشد.');

    $finfo = new finfo(FILEINFO_MIME_TYPE);
    $mime = $finfo->file($file['tmp_name']);
    $extensions = ['image/png'=>'png','image/jpeg'=>'jpg','image/webp'=>'webp'];
    if (!is_string($mime) || !isset($extensions[$mime])) throw new RuntimeException('فقط تصویر PNG، JPEG یا WebP پذیرفته می‌شود.');
    $dimensions = @getimagesize($file['tmp_name']);
    if (!is_array($dimensions) || ($dimensions['mime'] ?? '') !== $mime || (int)$dimensions[0] < 1 || (int)$dimensions[1] < 1 || (int)$dimensions[0] > 4096 || (int)$dimensions[1] > 4096 || (int)$dimensions[0] * (int)$dimensions[1] > 16_000_000) throw new RuntimeException('ساختار یا ابعاد تصویر معتبر نیست؛ حداکثر ابعاد ۴۰۹۶ پیکسل و ۱۶ مگاپیکسل است.');

    $assetRoot = realpath(__DIR__ . '/../assets');
    $directory = __DIR__ . '/../assets/content';
    if (!is_dir($directory) && !@mkdir($directory, 0755, true) && !is_dir($directory)) throw new RuntimeException('پوشهٔ تصاویر محتوا قابل ساخت نیست.');
    $realDirectory = realpath($directory);
    if ($assetRoot === false || $realDirectory === false || !str_starts_with($realDirectory, $assetRoot . DIRECTORY_SEPARATOR)) throw new RuntimeException('مسیر امن ذخیرهٔ تصویر در دسترس نیست.');
    $filename = bin2hex(random_bytes(16)) . '.' . $extensions[$mime];
    $target = $realDirectory . DIRECTORY_SEPARATOR . $filename;
    if (!move_uploaded_file($file['tmp_name'], $target)) throw new RuntimeException('ذخیرهٔ تصویر ممکن نشد.');
    @chmod($target, 0644);
    return 'assets/content/' . $filename;
}

function jacquard_delete_site_content_image(?string $path): void
{
    $safe = jacquard_site_content_image_url($path);
    if ($safe === null) return;
    $assetRoot = realpath(__DIR__ . '/../assets');
    $target = realpath(__DIR__ . '/../' . $safe);
    if ($assetRoot !== false && $target !== false && str_starts_with($target, $assetRoot . DIRECTORY_SEPARATOR) && is_file($target)) @unlink($target);
}
