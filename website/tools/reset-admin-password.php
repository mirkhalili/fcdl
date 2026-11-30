<?php
declare(strict_types=1);

// Run only from the hosting account's shell; this recovery tool is never a web endpoint.
if (PHP_SAPI !== 'cli') {
    http_response_code(404);
    exit;
}

function fail(string $message, int $code = 1): never
{
    fwrite(STDERR, $message . PHP_EOL);
    exit($code);
}

function readHiddenPassword(string $prompt): string
{
    if (PHP_OS_FAMILY === 'Windows' || !function_exists('shell_exec') || !function_exists('exec')) {
        fail('A Unix-like interactive terminal with stty is required; no password was changed.');
    }
    $tty = @fopen('/dev/tty', 'r');
    if ($tty === false) fail('Run this tool interactively from SSH/a terminal; no password was changed.');
    $state = shell_exec('stty -g < /dev/tty 2>/dev/null');
    if (!is_string($state) || trim($state) === '') {
        fclose($tty);
        fail('Could not read terminal settings; no password was changed.');
    }
    $output = [];
    $status = 0;
    exec('stty -echo < /dev/tty 2>/dev/null', $output, $status);
    if ($status !== 0) {
        fclose($tty);
        fail('Could not disable terminal echo; no password was changed.');
    }

    $value = false;
    try {
        fwrite(STDOUT, $prompt);
        $value = fgets($tty);
    } finally {
        shell_exec('stty ' . escapeshellarg(trim($state)) . ' < /dev/tty 2>/dev/null');
        fwrite(STDOUT, PHP_EOL);
        fclose($tty);
    }
    if (!is_string($value)) fail('Could not read password; no password was changed.');
    return rtrim($value, "\r\n");
}

$configPath = $argv[1] ?? (getenv('JACQUARD_CONFIG') ?: '');
if (!is_string($configPath) || $configPath === '') {
    fail('Usage: php tools/reset-admin-password.php /absolute/path/to/private/config.php');
}
if (is_link($configPath) || !is_file($configPath) || !is_readable($configPath) || !is_writable($configPath)) {
    fail('The config path must be an existing, readable and writable regular file; no password was changed.');
}
$configPath = realpath($configPath);
if ($configPath === false) fail('Could not resolve the config file; no password was changed.');
$publicRoot = realpath(dirname(__DIR__) . DIRECTORY_SEPARATOR . 'public');
if ($publicRoot !== false && ($configPath === $publicRoot || str_starts_with($configPath, $publicRoot . DIRECTORY_SEPARATOR))) {
    fail('The config file is inside the public web root; no password was changed.');
}

$source = file_get_contents($configPath);
if (!is_string($source)) fail('Could not read the config source; no password was changed.');
try {
    $tokens = token_get_all($source, TOKEN_PARSE);
} catch (ParseError $error) {
    fail('The config file has invalid PHP syntax; no password was changed.');
}
$offsets = [];
$offset = 0;
foreach ($tokens as $token) {
    $offsets[] = $offset;
    $offset += strlen(is_array($token) ? $token[1] : $token);
}
$nextSignificant = static function (array $all, int $index): ?int {
    for (; $index < count($all); $index++) {
        if (is_array($all[$index]) && in_array($all[$index][0], [T_WHITESPACE, T_COMMENT, T_DOC_COMMENT], true)) continue;
        return $index;
    }
    return null;
};
$returnIndexes = [];
foreach ($tokens as $index => $token) {
    if (is_array($token) && $token[0] === T_RETURN) $returnIndexes[] = $index;
}
if (count($returnIndexes) !== 1) fail('The config must contain one literal return array; no password was changed.');
$returnValue = $nextSignificant($tokens, $returnIndexes[0] + 1);
if ($returnValue === null) fail('The config must return an array; no password was changed.');
if ($tokens[$returnValue] === '[') {
    $arrayOpen = $returnValue;
    $arrayClose = ']';
} elseif (is_array($tokens[$returnValue]) && $tokens[$returnValue][0] === T_ARRAY) {
    $arrayOpen = $nextSignificant($tokens, $returnValue + 1);
    if ($arrayOpen === null || $tokens[$arrayOpen] !== '(') fail('The config must return a literal array; no password was changed.');
    $arrayClose = ')';
} else {
    fail('The config must return a literal array; no password was changed.');
}
$closers = ['[' => ']', '(' => ')', '{' => '}'];
$stack = [];
$arrayEnd = null;
for ($index = $arrayOpen; $index < count($tokens); $index++) {
    $text = is_array($tokens[$index]) ? null : $tokens[$index];
    if (is_string($text) && isset($closers[$text])) $stack[] = $closers[$text];
    elseif (in_array($text, [']', ')', '}'], true)) {
        if (array_pop($stack) !== $text) fail('The config array delimiters are invalid; no password was changed.');
        if ($stack === []) { $arrayEnd = $index; break; }
    }
}
if ($arrayEnd === null) fail('The config return array is incomplete; no password was changed.');

$matches = [];
$stack = [$arrayClose];
for ($index = $arrayOpen + 1; $index < $arrayEnd; $index++) {
    $token = $tokens[$index];
    $text = is_array($token) ? null : $token;
    if (is_string($text) && isset($closers[$text])) { $stack[] = $closers[$text]; continue; }
    if (in_array($text, [']', ')', '}'], true)) { array_pop($stack); continue; }
    if (count($stack) !== 1 || !is_array($token) || $token[0] !== T_CONSTANT_ENCAPSED_STRING || !in_array($token[1], ["'admin_hash'", '"admin_hash"'], true)) continue;
    $arrow = $nextSignificant($tokens, $index + 1);
    if ($arrow === null || !is_array($tokens[$arrow]) || $tokens[$arrow][0] !== T_DOUBLE_ARROW) {
        fail('admin_hash must be a top-level array key; no password was changed.');
    }
    $value = $nextSignificant($tokens, $arrow + 1);
    if ($value === null || $value >= $arrayEnd || !is_array($tokens[$value]) || $tokens[$value][0] !== T_CONSTANT_ENCAPSED_STRING) {
        fail('admin_hash must be a quoted literal in config.php; no password was changed.');
    }
    $matches[] = $value;
}
if (count($matches) !== 1) fail('Expected exactly one quoted top-level admin_hash entry; no password was changed.');

$first = readHiddenPassword('New administrator password (14+ characters): ');
$second = readHiddenPassword('Repeat the new password: ');
if (!preg_match('//u', $first) || preg_match_all('/./us', $first, $characters) === false || count($characters[0]) < 14 || strlen($first) > 72) {
    fail('Password must be valid UTF-8, at least 14 characters, and no more than 72 UTF-8 bytes; no password was changed.');
}
if (!hash_equals($first, $second)) fail('Passwords do not match; no password was changed.');

$newHash = password_hash($first, PASSWORD_DEFAULT);
if (!is_string($newHash)) fail('Password hashing failed; no password was changed.');
$valueToken = $matches[0];
$valueText = is_array($tokens[$valueToken]) ? $tokens[$valueToken][1] : (string)$tokens[$valueToken];
$updated = substr_replace($source, var_export($newHash, true), $offsets[$valueToken], strlen($valueText));
if (!is_string($updated)) fail('Could not prepare the config update; no password was changed.');

// The private config contains database and signing-key paths; never make it more exposed during reset.
$mode = 0600;
$tempPath = dirname($configPath) . DIRECTORY_SEPARATOR . '.' . basename($configPath) . '.reset-' . bin2hex(random_bytes(12));
$previousUmask = umask(0077);
try {
    $handle = @fopen($tempPath, 'xb');
} finally {
    umask($previousUmask);
}
if ($handle === false) fail('Could not create a private temporary config file; no password was changed.');
$written = 0;
$length = strlen($updated);
$writeFailed = false;
try {
    while ($written < $length) {
        $count = @fwrite($handle, substr($updated, $written));
        if (!is_int($count) || $count < 1) { $writeFailed = true; break; }
        $written += $count;
    }
    if (!$writeFailed && !@fflush($handle)) $writeFailed = true;
    if (!$writeFailed && function_exists('fsync')) @fsync($handle);
} finally {
    fclose($handle);
}
if ($writeFailed) {
    @unlink($tempPath);
    fail('Could not write the config; no password was changed.');
}
if (!@chmod($tempPath, $mode)) {
    @unlink($tempPath);
    fail('Could not preserve private config permissions; no password was changed.');
}
if (!@rename($tempPath, $configPath)) {
    @unlink($tempPath);
    fail('Could not atomically replace config.php; no password was changed.');
}

fwrite(STDOUT, 'Administrator password hash updated. Use the new password only on the private admin login page.' . PHP_EOL);
