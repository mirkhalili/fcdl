-- Back up first. Execute once on a fully migrated 040 database.
-- This migration is additive: existing device, installation, license, and release data is preserved.
CREATE TABLE IF NOT EXISTS admin_users (
 id BIGINT UNSIGNED NOT NULL AUTO_INCREMENT PRIMARY KEY,
 username VARCHAR(48) CHARACTER SET ascii COLLATE ascii_bin NOT NULL UNIQUE,
 display_name VARCHAR(120) NOT NULL,
 password_hash VARCHAR(255) NOT NULL,
 role ENUM('owner','admin','editor') NOT NULL DEFAULT 'editor',
 is_active TINYINT(1) NOT NULL DEFAULT 1,
 created_at DATETIME NOT NULL,
 last_login DATETIME NULL,
 INDEX(role,is_active)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS site_content (
 id BIGINT UNSIGNED NOT NULL AUTO_INCREMENT PRIMARY KEY,
 page_key ENUM('home','modules') NOT NULL DEFAULT 'home',
 title VARCHAR(160) NOT NULL,
 summary VARCHAR(500) NOT NULL DEFAULT '',
 body TEXT NOT NULL,
 image_path VARCHAR(255) NULL,
 link_label VARCHAR(80) NULL,
 link_url VARCHAR(512) NULL,
 sort_order SMALLINT NOT NULL DEFAULT 100,
 is_published TINYINT(1) NOT NULL DEFAULT 1,
 created_at DATETIME NOT NULL,
 updated_at DATETIME NOT NULL,
 INDEX(page_key,is_published,sort_order,id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
