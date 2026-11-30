<?php
declare(strict_types=1);

// Keep this version-free URL as the shareable entry point for the current release.
// The destination reads the active release manifest, so it changes automatically
// when a new installer is published without caching an old version-specific URL.
header('Cache-Control: no-store');
header('X-Content-Type-Options: nosniff');
header('Referrer-Policy: no-referrer');
header('Location: download-info.php', true, 302);
exit;
