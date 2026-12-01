<?php
declare(strict_types=1);

/** Authenticate the bootstrap owner from config.php and managed, database-backed panel accounts. */
function jacquard_admin_authenticate(PDO $db, array $config, string $username, string $password): ?array
{
    if ($username === '' || strlen($username) > 128 || $password === '' || strlen($password) > 1024) return null;

    $bootstrapUsername = $config['admin_username'] ?? null;
    $bootstrapHash = $config['admin_hash'] ?? null;
    $isBootstrapUsername = is_string($bootstrapUsername) && hash_equals($bootstrapUsername, $username);
    $find = $db->prepare('SELECT id,username,display_name,role,is_active,password_hash FROM admin_users WHERE username=? LIMIT 1');
    $find->execute([$username]);
    $account = $find->fetch(PDO::FETCH_ASSOC);

    if ($account) {
        if ((int)$account['is_active'] !== 1) return null;
        if ($account['role'] === 'owner') {
            // The bootstrap owner always authenticates against the private config hash.
            // Stale owner rows left behind after a config username change cannot sign in.
            if (!$isBootstrapUsername || !is_string($bootstrapHash) || $bootstrapHash === '' || !password_verify($password, $bootstrapHash)) return null;
        } else {
            // A managed account must never shadow the configured bootstrap identity.
            if ($isBootstrapUsername || !password_verify($password, (string)$account['password_hash'])) return null;
        }
        $db->prepare('UPDATE admin_users SET last_login=UTC_TIMESTAMP() WHERE id=?')->execute([(int)$account['id']]);
        unset($account['password_hash']);
        $account['id'] = (int)$account['id'];
        $account['is_active'] = 1;
        return $account;
    }

    if (!$isBootstrapUsername || !is_string($bootstrapHash) || $bootstrapHash === '' || !password_verify($password, $bootstrapHash)) return null;
    $insert = $db->prepare("INSERT IGNORE INTO admin_users(username,display_name,password_hash,role,is_active,created_at,last_login) VALUES(?,?,?,'owner',1,UTC_TIMESTAMP(),UTC_TIMESTAMP())");
    $insert->execute([$username, 'مدیر اصلی', $bootstrapHash]);
    $find->execute([$username]);
    $account = $find->fetch(PDO::FETCH_ASSOC);
    if (!$account || (int)$account['is_active'] !== 1 || $account['role'] !== 'owner' || !hash_equals($bootstrapUsername, (string)$account['username'])) return null;
    // This final check also protects the race where another account was inserted first.
    if (!password_verify($password, $bootstrapHash)) return null;
    unset($account['password_hash']);
    $account['id'] = (int)$account['id'];
    $account['is_active'] = 1;
    return $account;
}

function jacquard_admin_begin_session(array $account, array $config): void
{
    if (session_status() !== PHP_SESSION_ACTIVE) throw new RuntimeException('Admin session is not active.');
    session_regenerate_id(true);
    $_SESSION['admin'] = true;
    $_SESSION['admin_user_id'] = (int)$account['id'];
    $_SESSION['admin_username'] = (string)$account['username'];
    $_SESSION['admin_role'] = (string)$account['role'];
    $_SESSION['admin_name'] = (string)$account['display_name'];
    if (($account['role'] ?? '') === 'owner' && is_string($config['admin_hash'] ?? null) && $config['admin_hash'] !== '') {
        $_SESSION['admin_owner_config_fingerprint'] = hash('sha256', $config['admin_hash']);
    } else {
        unset($_SESSION['admin_owner_config_fingerprint']);
    }
    $_SESSION['csrf'] = bin2hex(random_bytes(32));
}

/** Re-read the account on every request so disabled users, changed roles and owner config changes take effect immediately. */
function jacquard_admin_current(PDO $db, array $config): ?array
{
    if (empty($_SESSION['admin'])) return null;
    $id = $_SESSION['admin_user_id'] ?? null;
    if (!is_int($id) && !(is_string($id) && ctype_digit($id))) {
        jacquard_admin_forget_session();
        return null;
    }
    $stmt = $db->prepare('SELECT id,username,display_name,role,is_active,created_at,last_login FROM admin_users WHERE id=? LIMIT 1');
    $stmt->execute([(int)$id]);
    $account = $stmt->fetch(PDO::FETCH_ASSOC);
    if (!$account || (int)$account['is_active'] !== 1 || !in_array($account['role'], ['owner','admin','editor'], true)) {
        jacquard_admin_forget_session();
        return null;
    }
    if ($account['role'] === 'owner') {
        $username = $config['admin_username'] ?? null;
        $hash = $config['admin_hash'] ?? null;
        $fingerprint = $_SESSION['admin_owner_config_fingerprint'] ?? null;
        if (!is_string($username) || !is_string($hash) || $hash === '' || !is_string($fingerprint) ||
            !hash_equals($username, (string)$account['username']) || !hash_equals($fingerprint, hash('sha256', $hash))) {
            jacquard_admin_forget_session();
            return null;
        }
    } else {
        unset($_SESSION['admin_owner_config_fingerprint']);
    }
    $account['id'] = (int)$account['id'];
    $account['is_active'] = 1;
    $_SESSION['admin_username'] = (string)$account['username'];
    $_SESSION['admin_role'] = (string)$account['role'];
    $_SESSION['admin_name'] = (string)$account['display_name'];
    return $account;
}

function jacquard_admin_can(?array $account, string $capability): bool
{
    if ($account === null) return false;
    if (($account['role'] ?? '') === 'owner') return true;
    return match ($capability) {
        'content' => in_array($account['role'] ?? '', ['admin','editor'], true),
        'customers', 'devices', 'releases' => ($account['role'] ?? '') === 'admin',
        'users' => false,
        default => false,
    };
}

function jacquard_admin_forget_session(): void
{
    if (session_status() !== PHP_SESSION_ACTIVE) return;
    $_SESSION = [];
    if (ini_get('session.use_cookies')) {
        $params = session_get_cookie_params();
        setcookie(session_name(), '', ['expires'=>time()-42000,'path'=>$params['path'],'domain'=>$params['domain'],'secure'=>$params['secure'],'httponly'=>$params['httponly'],'samesite'=>$params['samesite'] ?? 'Strict']);
    }
    session_destroy();
}
