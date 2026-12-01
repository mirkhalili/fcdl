#!/usr/bin/env bash
set -euo pipefail
trap 'status=$?; printf "::error file=website/tests/smoke.sh,line=%d,title=Website smoke test failed::%s\n" "$LINENO" "$BASH_COMMAND"; exit "$status"' ERR
find website -name '*.php' -print0 | xargs -0 -n1 php -l
node --check website/public/assets/home.js
node --check website/public/assets/modules.js
node --check website/public/assets/admin.js
node --check website/tools/admin-hash-generator.js
test_hash=$(node - <<'NODE'
const bcrypt = require('./website/tools/vendor/bcrypt.min.js');
const password = 'offline-hash-ci-test';
const hash = bcrypt.hashSync(password, 12);
if (!hash.startsWith('$2a$12$')) process.exit(1);
process.stdout.write('$2y$' + hash.slice(4));
NODE
)
TEST_ADMIN_HASH="$test_hash" php -r '$hash=getenv("TEST_ADMIN_HASH"); if (!is_string($hash) || !password_verify("offline-hash-ci-test", $hash)) { fwrite(STDERR,"Offline hash helper is not compatible with PHP password_verify.\n"); exit(1); } echo "Offline hash helper interoperability passed.\n";'
php website/tests/jalali.php
mysql -h 127.0.0.1 -uroot -ptest-only-password -e 'CREATE DATABASE jacquard_migration CHARACTER SET utf8mb4'
mysql -h 127.0.0.1 -uroot -ptest-only-password jacquard_migration < website/tests/schema-038.sql
mysql -h 127.0.0.1 -uroot -ptest-only-password jacquard_migration -e "INSERT INTO installations VALUES ('3b01a77c-85a6-491e-94d8-28c4ec5e7138', REPEAT('a',64),REPEAT('A',64),'approved',UTC_TIMESTAMP(),UTC_TIMESTAMP(),'127.0.0.1','v','os','cpu',1,'pc'), ('f6bc3945-7683-4da5-b3c8-4d6e69d845f8',REPEAT('b',64),REPEAT('A',64),'blocked',UTC_TIMESTAMP(),UTC_TIMESTAMP(),'127.0.0.1','v','os','cpu',1,'pc'); INSERT INTO execution_events(installation_id,observed_at,ip) VALUES ('3b01a77c-85a6-491e-94d8-28c4ec5e7138',UTC_TIMESTAMP(),'127.0.0.1');"
mysql -h 127.0.0.1 -uroot -ptest-only-password jacquard_migration < website/private/migrate-038-to-039.sql
mysql -h 127.0.0.1 -uroot -ptest-only-password jacquard_migration < website/private/migrate-039-to-040.sql
[[ $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_migration -e 'SELECT status FROM devices') == blocked ]]
[[ $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_migration -e 'SELECT COUNT(*) FROM execution_events WHERE os_version=""') == 1 ]]
mysql -h 127.0.0.1 -uroot -ptest-only-password jacquard_migration < website/private/migrate-040-to-041.sql
[[ $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_migration -e "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='jacquard_migration' AND table_name IN ('admin_users','site_content')") == 2 ]]
[[ $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_migration -e 'SELECT status FROM devices') == blocked ]]
[[ $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_migration -e 'SELECT COUNT(*) FROM execution_events') == 1 ]]
[[ $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_migration -e 'SELECT COUNT(*) FROM installations') == 2 ]]
mysql -h 127.0.0.1 -uroot -ptest-only-password jacquard_test < website/private/schema.sql
config=$(mktemp)
export JACQUARD_TEST_RELEASES=$(mktemp -d)
export JACQUARD_TEST_KEY="$JACQUARD_TEST_RELEASES/license.pem"
openssl ecparam -name prime256v1 -genkey -noout -out "$JACQUARD_TEST_KEY"
openssl pkey -in "$JACQUARD_TEST_KEY" -pubout -out "$JACQUARD_TEST_RELEASES/public.pem"
cleanup_files=()
trap 'if [[ -n "${server:-}" ]]; then kill "$server" 2>/dev/null || true; fi; rm -f "$config" "${cleanup_files[@]}"; rm -rf "$JACQUARD_TEST_RELEASES"' EXIT
test_admin_hash=$(php -r 'echo password_hash("test-only-admin-password", PASSWORD_DEFAULT);')
cat > "$config" <<PHP
<?php return ['db_dsn'=>'mysql:host=127.0.0.1;dbname=jacquard_test;charset=utf8mb4','db_user'=>'root','db_password'=>'test-only-password','admin_username'=>'test-admin','admin_hash'=>'$test_admin_hash','download_dir'=>getenv('JACQUARD_TEST_RELEASES'),'base_path'=>'','allow_local_http'=>true,'license_private_key'=>getenv('JACQUARD_TEST_KEY')];
PHP
export JACQUARD_CONFIG="$config"
php -S 127.0.0.1:18999 -t website/public >/tmp/jacquard-php.log 2>&1 & server=$!
sleep 2
home=$(curl -fsS http://127.0.0.1:18999/)
[[ "$home" == *'تار و پود'* && "$home" == *'href="latest.php"'* && "$home" == *'href="modules.php"'* && "$home" == *'ماژول‌های برنامه'* && "$home" == *'دریافت آخرین نسخه'* && "$home" == *'data-carousel-next'* && "$home" == *'assets/banners/jacquard-weave-banner.jpg'* && "$home" == *'assets/banners/vector-design-banner.jpg'* && "$home" == *'assets/banners/fabric-simulation-banner.jpg'* ]]
modules_page=$(curl -fsS http://127.0.0.1:18999/modules.php)
[[ "$modules_page" == *'مرجع ماژول‌ها'* && "$modules_page" == *'مدیریت رنگ'* && "$modules_page" == *'خروجی ماشین'* && "$modules_page" == *'data-module-filter="all"'* && "$modules_page" == *'modules.js'* ]]
[[ $(grep -o 'data-module-card' <<<"$modules_page" | wc -l) -eq 34 ]]
latest_redirect=$(curl -sS -o /dev/null -w '%{http_code} %{redirect_url}' http://127.0.0.1:18999/latest.php)
[[ "$latest_redirect" == '302 http://127.0.0.1:18999/download-info.php' ]]
latest_page=$(curl -fsSL http://127.0.0.1:18999/latest.php)
[[ "$latest_page" == *'href="latest.php"'* && "$latest_page" == *'فایل نصب هنوز آماده نیست'* ]]
user_center=$(curl -fsS http://127.0.0.1:18999/user-center.php)
[[ "$user_center" == *'مرکز کاربران'* && "$user_center" == *'id="installation"'* && "$user_center" == *'حساب جداگانه یا رمز کاربری'* ]]
request='{"installationId":"3b01a77c-85a6-491e-94d8-28c4ec5e7138","secret":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","device":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","licenseProtocol":2,"appVersion":"test","osVersion":"Windows","cpuModel":"CPU","ramBytes":1024,"machineName":"PC","customerName":"First User","phone":"123","city":"Utrecht"}'
first=$(curl -fsS -H 'Content-Type: application/json' --data "$request" http://127.0.0.1:18999/api.php)
[[ "$first" == *'"status":"pending"'* ]]
[[ $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT customer_name FROM devices') == 'First User' ]]
export REQUEST_JSON="$request"
legacy_report=$(python3 - <<'PYTEST'
import os,json
r=json.loads(os.environ['REQUEST_JSON']);r['reportOnly']=True;print(json.dumps(r))
PYTEST
)
report_code=$(curl -sS -o /dev/null -w '%{http_code}' -H 'Content-Type: application/json' --data "$legacy_report" http://127.0.0.1:18999/api.php)
[[ "$report_code" == 400 && $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT COUNT(*) FROM execution_events') == 1 ]]
report_request=$(python3 - <<'PYTEST'
import os,json
r=json.loads(os.environ['REQUEST_JSON']);r.update(reportOnly=True,licenseProtocol=3,customerName='Report must not overwrite',phone='999',city='Nowhere',osVersion='Report OS',cpuModel='Report CPU',machineName='Report PC');print(json.dumps(r))
PYTEST
)
report_reply=$(curl -fsS -H 'Content-Type: application/json' --data "$report_request" http://127.0.0.1:18999/api.php)
[[ "$report_reply" == *'"status":"reported"'* && $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT COUNT(*) FROM devices') == 1 && $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT customer_name FROM devices') == 'First User' && $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT cpu_model FROM installations') == 'Report CPU' ]]
[[ $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT COUNT(*) FROM execution_events') == 2 ]]
report_uninstalled=$(python3 - <<'PYTEST'
import os,json
r=json.loads(os.environ['REQUEST_JSON']);r.update(installationId='f6bc3945-7683-4da5-b3c8-4d6e69d845f8',secret='b'*64,reportOnly=True,licenseProtocol=3);print(json.dumps(r))
PYTEST
)
uninstalled_report=$(curl -fsS -H 'Content-Type: application/json' --data "$report_uninstalled" http://127.0.0.1:18999/api.php)
[[ "$uninstalled_report" == *'"status":"not_registered"'* && $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT COUNT(*) FROM installations') == 1 && $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT COUNT(*) FROM execution_events') == 2 ]]
unknown_report=$(python3 - <<'PYTEST'
import os,json
r=json.loads(os.environ['REQUEST_JSON']);r.update(installationId='f6bc3945-7683-4da5-b3c8-4d6e69d845f8',secret='b'*64,device='B'*64,reportOnly=True,licenseProtocol=3);print(json.dumps(r))
PYTEST
)
unknown_report_reply=$(curl -fsS -H 'Content-Type: application/json' --data "$unknown_report" http://127.0.0.1:18999/api.php)
[[ "$unknown_report_reply" == *'"status":"not_registered"'* && $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT COUNT(*) FROM devices') == 1 ]]
lookup_pending=$(python3 - <<'PYTEST'
import os,json
r=json.loads(os.environ['REQUEST_JSON']);r['checkOnly']=True;print(json.dumps(r))
PYTEST
)
pending_lookup=$(curl -fsS -H 'Content-Type: application/json' --data "$lookup_pending" http://127.0.0.1:18999/api.php)
[[ "$pending_lookup" == *'"status":"not_licensed"'* && $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT COUNT(*) FROM execution_events') == 2 ]]
mysql -h 127.0.0.1 -uroot -ptest-only-password jacquard_test -e "UPDATE devices SET status='blocked'"
second=$(curl -fsS -H 'Content-Type: application/json' --data "$request" http://127.0.0.1:18999/api.php)
[[ "$second" == *'"status":"blocked"'* ]]
mysql -h 127.0.0.1 -uroot -ptest-only-password jacquard_test -e "UPDATE devices SET status='approved',activation_code='arbitrary-unchecked-code'"
approved=$(curl -fsS -H 'Content-Type: application/json' --data "$request" http://127.0.0.1:18999/api.php)
export APPROVED_REPLY="$approved"
approved_token=$(python3 -c 'import json,os; print(json.loads(os.environ["APPROVED_REPLY"])["token"])')
python3 - <<'PYTEST'
import os,json,base64,pathlib,time
r=json.loads(os.environ['APPROVED_REPLY']); assert r['status']=='approved'
parts=r['token'].split('.'); assert len(parts)==3 and parts[0]=='JSL1'
def dec(s): return base64.urlsafe_b64decode(s+'='*(-len(s)%4))
payload=dec(parts[1]); signature=dec(parts[2]); c=json.loads(payload)
assert c['version']==1 and c['product']=='JacquardStudio' and c['device']=='A'*64 and c['licenseId']=='3b01a77c-85a6-491e-94d8-28c4ec5e7138'
assert c['expiresAt']-c['issuedAt']==604800 and c['notBefore']<=int(time.time())<c['expiresAt']
assert r['activationCode']=='arbitrary-unchecked-code' and c['activationHash']==__import__('hashlib').sha256(r['activationCode'].encode()).hexdigest().upper() and c['licenseExpiresAt'] is None
p=pathlib.Path(os.environ['JACQUARD_TEST_RELEASES']); (p/'payload').write_bytes(payload);(p/'signature').write_bytes(signature)
PYTEST
openssl dgst -sha256 -verify "$JACQUARD_TEST_RELEASES/public.pem" -signature "$JACQUARD_TEST_RELEASES/signature" "$JACQUARD_TEST_RELEASES/payload"
lookup_request=$(python3 - <<'PYTEST'
import os,json
r=json.loads(os.environ['REQUEST_JSON']);r.update(checkOnly=True,customerName='Lookup must not update',phone='999',city='Nowhere',osVersion='Do not store',cpuModel='Do not store',ramBytes=0,machineName='Do not store');print(json.dumps(r))
PYTEST
)
lookup=$(curl -fsS -H 'Content-Type: application/json' --data "$lookup_request" http://127.0.0.1:18999/api.php)
export LOOKUP_REPLY="$lookup"
python3 - <<'PYTEST'
import os,json,base64
r=json.loads(os.environ['LOOKUP_REPLY']);assert r['status']=='approved' and r['activationCode']=='arbitrary-unchecked-code'
p=r['token'].split('.')[1];c=json.loads(base64.urlsafe_b64decode(p+'='*(-len(p)%4)))
assert c['device']=='A'*64 and c['licenseId']=='3b01a77c-85a6-491e-94d8-28c4ec5e7138'
PYTEST
[[ $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT customer_name FROM devices') == 'First User' ]]
[[ $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT COUNT(*) FROM execution_events') == 4 ]]
unknown_lookup=$(python3 - <<'PYTEST'
import os,json
r=json.loads(os.environ['REQUEST_JSON']);r.update(installationId='f6bc3945-7683-4da5-b3c8-4d6e69d845f8',secret='b'*64,device='B'*64,checkOnly=True);print(json.dumps(r))
PYTEST
)
unknown_reply=$(curl -fsS -H 'Content-Type: application/json' --data "$unknown_lookup" http://127.0.0.1:18999/api.php)
[[ "$unknown_reply" == *'"status":"not_licensed"'* && $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT COUNT(*) FROM devices') == 1 ]]

wrong=${request/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa/bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb}
code=$(curl -sS -o /dev/null -w '%{http_code}' -H 'Content-Type: application/json' --data "$wrong" http://127.0.0.1:18999/api.php)
[[ "$code" == 403 ]]
count=$(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT COUNT(*) FROM execution_events')
[[ "$count" == 4 ]]
# The device expiry limits the signed lease, and reinstallation inherits device approval.
mysql -h 127.0.0.1 -uroot -ptest-only-password jacquard_test -e "UPDATE devices SET expires_at=UTC_TIMESTAMP()+INTERVAL 1 HOUR"
short=$(curl -fsS -H 'Content-Type: application/json' --data "$request" http://127.0.0.1:18999/api.php)
export SHORT_REPLY="$short"
python3 - <<'PYTEST'
import os,json,base64
r=json.loads(os.environ['SHORT_REPLY']); p=r['token'].split('.')[1]; c=json.loads(base64.urlsafe_b64decode(p+'='*(-len(p)%4)))
assert r['status']=='approved' and 0 < c['expiresAt']-c['issuedAt'] <= 3600 and c['licenseExpiresAt']==c['expiresAt']
PYTEST
mysql -h 127.0.0.1 -uroot -ptest-only-password jacquard_test -e "UPDATE devices SET expires_at=UTC_TIMESTAMP()-INTERVAL 1 SECOND"
expired=$(curl -fsS -H 'Content-Type: application/json' --data "$request" http://127.0.0.1:18999/api.php)
[[ "$expired" == *'"status":"expired"'* && "$expired" == *'"token":null'* ]]
mysql -h 127.0.0.1 -uroot -ptest-only-password jacquard_test -e "UPDATE devices SET expires_at=NULL"
reinstall=${request/3b01a77c-85a6-491e-94d8-28c4ec5e7138/f6bc3945-7683-4da5-b3c8-4d6e69d845f8}
reinstalled=$(curl -fsS -H 'Content-Type: application/json' --data "$reinstall" http://127.0.0.1:18999/api.php)
[[ "$reinstalled" == *'"status":"approved"'* ]]
# Old clients cannot consume a lease without checking the stored authorization.
legacy=${request/\"licenseProtocol\":2,/}
legacy_reply=$(curl -fsS -H 'Content-Type: application/json' --data "$legacy" http://127.0.0.1:18999/api.php)
[[ "$legacy_reply" == *'"status":"upgrade_required"'* && "$legacy_reply" == *'"token":null'* ]]

[[ $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT COUNT(*) FROM devices') == 1 ]]

cookies=$(mktemp); admin_cookies=$(mktemp); editor_cookies=$(mktemp); html=$(mktemp); fake=$(mktemp); downloaded=$(mktemp); version_file=$(mktemp); checksum_file=$(mktemp); image_file=$(mktemp); headers=$(mktemp)
cleanup_files=("$cookies" "$admin_cookies" "$editor_cookies" "$html" "$fake" "$downloaded" "$version_file" "$checksum_file" "$image_file" "$headers")
curl -fsS http://127.0.0.1:18999/download-info.php > "$html"
grep -q 'فایل نصب هنوز آماده نیست' "$html"
curl -fsS -c "$cookies" http://127.0.0.1:18999/admin.php > "$html"
csrf=$(sed -n 's/.*name="csrf" value="\([a-f0-9]*\)".*/\1/p' "$html" | head -1)
[[ ${#csrf} == 64 ]]
curl -fsS -b "$cookies" http://127.0.0.1:18999/releases.php > "$html"
grep -q 'ورود مدیر لازم است' "$html"
curl -fsS -b "$cookies" -c "$cookies" -X POST -d "csrf=$csrf&action=login&username=test-admin&password=test-only-admin-password" http://127.0.0.1:18999/admin.php -o /dev/null
curl -fsS -b "$cookies" http://127.0.0.1:18999/admin.php > "$html"
grep -q 'انتشار نسخه' "$html"
grep -q 'کاربران پنل' "$html";grep -q 'محتوای سایت' "$html";grep -q 'دستگاه‌ها' "$html"
[[ $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e "SELECT role FROM admin_users WHERE username='test-admin'") == owner ]]
! grep -q 'انتشار نسخهٔ تازه' "$html"
! grep -q 'فایل checksum نصب‌کننده' "$html"
curl -fsS -b "$cookies" http://127.0.0.1:18999/releases.php > "$html"
grep -q 'انتشار نسخهٔ تازه' "$html";grep -q 'فایل checksum نصب‌کننده' "$html";grep -q 'name="md5_file"' "$html";grep -q 'latest.php' "$html";! grep -q 'name="md5"' "$html"
grep -q 'انتشار نسخه' "$html";grep -q 'محتوای سایت' "$html";grep -q 'کاربران پنل' "$html"
csrf=$(sed -n 's/.*name="csrf" value="\([a-f0-9]*\)".*/\1/p' "$html" | head -1)

# The owner can create separate admin and editor accounts; their capabilities are server-enforced.
curl -fsS -b "$cookies" http://127.0.0.1:18999/admin-users.php > "$html"
grep -q 'تعریف کاربر پنل' "$html"
owner_csrf=$(sed -n 's/.*name="csrf" value="\([a-f0-9]*\)".*/\1/p' "$html" | head -1)
curl -fsS -b "$cookies" -c "$cookies" -X POST \
  --data-urlencode "csrf=$owner_csrf" --data-urlencode 'action=save_user' \
  --data-urlencode 'username=test-manager' \
  --data-urlencode 'display_name=مدیر آزمایش' --data-urlencode 'role=admin' \
  --data-urlencode 'is_active=1' --data-urlencode 'password=test-manager-password-2026' \
  http://127.0.0.1:18999/admin-users.php -o /dev/null
curl -fsS -b "$cookies" -c "$cookies" -X POST \
  --data-urlencode "csrf=$owner_csrf" --data-urlencode 'action=save_user' \
  --data-urlencode 'username=test-editor' \
  --data-urlencode 'display_name=ویراستار آزمایش' --data-urlencode 'role=editor' \
  --data-urlencode 'is_active=1' --data-urlencode 'password=test-editor-password-2026' \
  http://127.0.0.1:18999/admin-users.php -o /dev/null
[[ $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e "SELECT COUNT(*) FROM admin_users WHERE username IN ('test-manager','test-editor') AND is_active=1") == 2 ]]

curl -fsS -c "$admin_cookies" http://127.0.0.1:18999/admin.php > "$html"
admin_login_csrf=$(sed -n 's/.*name="csrf" value="\([a-f0-9]*\)".*/\1/p' "$html" | head -1)
curl -fsS -b "$admin_cookies" -c "$admin_cookies" -X POST \
  --data-urlencode "csrf=$admin_login_csrf" --data-urlencode 'action=login' \
  --data-urlencode 'username=test-manager' --data-urlencode 'password=test-manager-password-2026' \
  http://127.0.0.1:18999/admin.php -o /dev/null
curl -fsS -b "$admin_cookies" http://127.0.0.1:18999/admin.php > "$html"
grep -q 'مدیر آزمایش' "$html";grep -q 'مشتریان و مجوزها' "$html"
curl -fsS -b "$admin_cookies" http://127.0.0.1:18999/admin-customers.php > "$html"
grep -q 'مشتریان و مجوزها' "$html";grep -q 'First User' "$html";grep -q 'مدیریت پرونده' "$html"
curl -fsS -b "$admin_cookies" http://127.0.0.1:18999/releases.php > "$html"
grep -q 'name="md5_file"' "$html"
code=$(curl -sS -b "$admin_cookies" -o "$html" -w '%{http_code}' http://127.0.0.1:18999/admin-users.php)
[[ "$code" == 403 ]]

curl -fsS -c "$editor_cookies" http://127.0.0.1:18999/admin.php > "$html"
editor_login_csrf=$(sed -n 's/.*name="csrf" value="\([a-f0-9]*\)".*/\1/p' "$html" | head -1)
curl -fsS -b "$editor_cookies" -c "$editor_cookies" -X POST \
  --data-urlencode "csrf=$editor_login_csrf" --data-urlencode 'action=login' \
  --data-urlencode 'username=test-editor' --data-urlencode 'password=test-editor-password-2026' \
  http://127.0.0.1:18999/admin.php -o /dev/null
curl -fsS -b "$editor_cookies" http://127.0.0.1:18999/admin-content.php > "$html"
grep -q 'افزودن محتوا به سایت' "$html";grep -q 'ویراستار آزمایش' "$html"
! grep -q 'مشتریان و مجوزها' "$html";! grep -q 'کاربران پنل' "$html"
for restricted in admin.php admin-customers.php releases.php admin-users.php; do
  code=$(curl -sS -b "$editor_cookies" -o /dev/null -w '%{http_code}' "http://127.0.0.1:18999/$restricted")
  [[ "$code" == 403 ]]
done
editor_csrf=$(sed -n 's/.*name="csrf" value="\([a-f0-9]*\)".*/\1/p' "$html" | head -1)

# An editor can publish safely escaped content with a validated image; deletion removes the image too.
python3 - "$image_file" <<'PYTEST'
import struct,sys,zlib
path=sys.argv[1]
def chunk(kind,data):
    return struct.pack('>I',len(data))+kind+data+struct.pack('>I',zlib.crc32(kind+data)&0xffffffff)
png=b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',1,1,8,6,0,0,0))+chunk(b'IDAT',zlib.compress(b'\x00\xff\x00\x00\xff'))+chunk(b'IEND',b'')
open(path,'wb').write(png)
PYTEST
content_body=$'<script>alert(1)</script>\nدرود از smoke test'
curl -fsS -b "$editor_cookies" -c "$editor_cookies" -F "csrf=$editor_csrf" -F 'action=save_content' \
  -F 'page_key=home' -F 'title=Smoke CMS block' -F 'summary=Public smoke summary' \
  --form-string "body=$content_body" -F 'link_label=Module guide' -F 'link_url=modules.php' \
  -F 'sort_order=9' -F 'is_published=1' -F "image_file=@$image_file;filename=guide.png" \
  http://127.0.0.1:18999/admin-content.php -o /dev/null
content_id=$(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e "SELECT id FROM site_content WHERE title='Smoke CMS block'")
[[ -n "$content_id" ]]
curl -fsS http://127.0.0.1:18999/ > "$html"
grep -q 'Smoke CMS block' "$html";grep -q 'Public smoke summary' "$html";grep -q 'Module guide' "$html"
grep -q '&lt;script&gt;alert(1)&lt;/script&gt;' "$html";! grep -q '<script>alert(1)</script>' "$html"
content_image=$(grep -o 'assets/content/[a-f0-9]*\.png' "$html" | head -1)
[[ -n "$content_image" ]]
curl -fsS "http://127.0.0.1:18999/$content_image" -o "$downloaded"
cmp "$image_file" "$downloaded"
curl -fsS -b "$editor_cookies" http://127.0.0.1:18999/admin-content.php > "$html"
grep -q 'Smoke CMS block' "$html";grep -q 'name="image_file"' "$html"
curl -fsS -b "$editor_cookies" -X POST --data-urlencode "csrf=$editor_csrf" \
  --data-urlencode 'action=delete_content' --data-urlencode "id=$content_id" \
  http://127.0.0.1:18999/admin-content.php > /dev/null
curl -fsS http://127.0.0.1:18999/ > "$html"
! grep -q 'Smoke CMS block' "$html"
code=$(curl -sS -o /dev/null -w '%{http_code}' "http://127.0.0.1:18999/$content_image")
[[ "$code" == 404 ]]

device=AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA
# Site accepts an opaque code without checking its signature or device; date is mandatory.
mysql -h 127.0.0.1 -uroot -ptest-only-password jacquard_test -e "UPDATE devices SET status='pending',activation_code=NULL"
curl -fsS -b "$cookies" "http://127.0.0.1:18999/admin.php?device=$device" > "$html"
grep -q 'آخرین روز اعتبار (شمسی)' "$html"
curl -fsS -b "$cookies" --data-urlencode "csrf=$csrf" --data-urlencode 'action=save_device' --data-urlencode "device=$device" --data-urlencode 'status=approved' --data-urlencode 'activation_code=not-a-signed-code' http://127.0.0.1:18999/admin.php > "$html"
grep -q 'برای فعال‌سازی، تاریخ پایان اعتبار را تعیین کنید.' "$html"
curl -fsS -b "$cookies" --data-urlencode "csrf=$csrf" --data-urlencode 'action=save_device' --data-urlencode "device=$device" --data-urlencode 'status=pending' --data-urlencode 'activation_code=not-a-signed-code' --data-urlencode 'expiry=۱۴۶۸/۱۰/۱۲' --data-urlencode 'customer_name=Test User' --data-urlencode 'phone=12345' --data-urlencode 'city=Amsterdam' --data-urlencode 'notes=<script>' http://127.0.0.1:18999/admin.php > "$html"
grep -q 'Test User' "$html"; grep -q 'Amsterdam' "$html"
mysql -h 127.0.0.1 -uroot -ptest-only-password jacquard_test -e "UPDATE installations SET last_seen='2023-03-21 12:34:56'; UPDATE execution_events SET observed_at='2023-03-21 12:34:56'"
curl -fsS -b "$cookies" "http://127.0.0.1:18999/admin.php?device=$device" > "$html"
grep -q 'تاریخچه اتصال' "$html";grep -q 'Windows' "$html";grep -q '&lt;script&gt;' "$html";grep -q '۱۴۶۸/۱۰/۱۲' "$html";grep -q '۱۴۰۲/۰۱/۰۱ ۱۲:۳۴ UTC' "$html";grep -q 'not-a-signed-code' "$html"
! grep -Eq '20[0-9]{2}-[0-9]{2}-[0-9]{2}' "$html"
online=$(curl -fsS -H 'Content-Type: application/json' --data "$request" http://127.0.0.1:18999/api.php)
export ONLINE_REPLY="$online";python3 - <<'PYTEST'
import json,os
import hashlib,base64
r=json.loads(os.environ['ONLINE_REPLY']); assert r['status']=='approved' and r['activationCode']=='not-a-signed-code'
p=r['token'].split('.')[1]; c=json.loads(base64.urlsafe_b64decode(p+'='*(-len(p)%4)))
assert c['activationHash']==hashlib.sha256(r['activationCode'].encode()).hexdigest().upper() and c['licenseExpiresAt']>c['expiresAt']

PYTEST

[[ $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e "SELECT expires_at FROM devices") == '2090-01-02 00:00:00' ]]
code=$(curl -sS -o /dev/null -w '%{http_code}' --data "csrf=$csrf&action=delete_device&device=$device" http://127.0.0.1:18999/admin.php)
[[ "$code" == 403 ]]
{ printf MZ; head -c 2048 /dev/zero; } > "$fake"
printf '044.0.0.0-a2\n' > "$version_file"
md5=$(md5sum "$fake" | awk '{print $1}')
sha256=$(sha256sum "$fake" | awk '{print $1}')
printf '%s  JacquardStudio-Setup.exe\n' "$md5" > "$checksum_file"
curl -fsSL -b "$cookies" -F "csrf=$csrf" -F 'action=upload' -F "installer=@$fake;filename=setup.exe" -F "version_file=@$version_file;filename=version.txt" -F "md5_file=@$checksum_file;filename=MD5.txt" http://127.0.0.1:18999/releases.php > "$html"
grep -q 'نسخهٔ 044.0.0.0-a2 با MD5' "$html"
curl -fsS -b "$cookies" http://127.0.0.1:18999/releases.php > "$html"
grep -q 'به‌روزرسانی (شمسی، UTC)' "$html"
printf '%s\n' "$md5" > "$checksum_file"
curl -fsSL -b "$cookies" -F "csrf=$csrf" -F 'action=upload' -F "installer=@$fake;filename=setup.exe" -F "version_file=@$version_file;filename=version.txt" -F "md5_file=@$checksum_file;filename=MD5.txt" http://127.0.0.1:18999/releases.php > "$html"
grep -q 'نسخهٔ 044.0.0.0-a2 با MD5' "$html"
! grep -Eq '20[0-9]{2}-[0-9]{2}-[0-9]{2}T' "$html"
manifest=$(curl -fsS 'http://127.0.0.1:18999/download.php?manifest=1')
export TEST_RELEASE_MANIFEST="$manifest" TEST_INSTALLER="$fake"
python3 - <<'PYTEST'
import hashlib,json,os,pathlib
m=json.loads(os.environ['TEST_RELEASE_MANIFEST']);data=pathlib.Path(os.environ['TEST_INSTALLER']).read_bytes()
assert m['product']=='JacquardStudio' and m['version']=='044.0.0.0-a2'
assert m['filename']=='JacquardStudio-Setup-044.0.0.0-a2.exe'
assert m['md5']==hashlib.md5(data).hexdigest() and m['sha256']==hashlib.sha256(data).hexdigest() and m['size']==len(data)
assert m['publishedAt'] and m['download']=='download.php'
PYTEST
curl -fsS http://127.0.0.1:18999/download-info.php > "$html"
grep -q 'JacquardStudio-Setup-044.0.0.0-a2.exe' "$html"
grep -q 'آخرین به‌روزرسانی' "$html"
grep -q '044.0.0.0-a2' "$html"
grep -q "$md5" "$html"
grep -q "$sha256" "$html"
grep -q 'حجم فایل' "$html"
! grep -Eq '20[0-9]{2}-[0-9]{2}-[0-9]{2}' "$html"
curl -fsSL http://127.0.0.1:18999/latest.php > "$html"
grep -q 'JacquardStudio-Setup-044.0.0.0-a2.exe' "$html"
grep -q 'نشانی پایدار این صفحه' "$html"
curl -fsS -D "$headers" -o "$downloaded" http://127.0.0.1:18999/download.php
cmp "$fake" "$downloaded"
grep -Fiq 'Content-Disposition: attachment; filename="JacquardStudio-Setup-044.0.0.0-a2.exe"' "$headers"
printf '00000000000000000000000000000000  JacquardStudio-Setup.exe\n' > "$checksum_file"
curl -fsS -b "$cookies" -F "csrf=$csrf" -F 'action=upload' -F "installer=@$fake;filename=setup.exe" -F "version_file=@$version_file;filename=version.txt" -F "md5_file=@$checksum_file;filename=MD5.txt" http://127.0.0.1:18999/releases.php > "$html"
grep -q 'MD5 واردشده با فایل نصب مطابقت ندارد' "$html"
printf 'not-a-checksum\n' > "$checksum_file"
curl -fsS -b "$cookies" -F "csrf=$csrf" -F 'action=upload' -F "installer=@$fake;filename=setup.exe" -F "version_file=@$version_file;filename=version.txt" -F "md5_file=@$checksum_file;filename=MD5.txt" http://127.0.0.1:18999/releases.php > "$html"
grep -q 'محتوای فایل checksum' "$html"
curl -fsS -b "$cookies" -F "csrf=$csrf" -F 'action=upload' -F "installer=@$fake;filename=setup.exe" -F "version_file=@$version_file;filename=version.txt" http://127.0.0.1:18999/releases.php > "$html"
grep -q 'فایل MD5.txt را بارگذاری کنید' "$html"
curl -fsS 'http://127.0.0.1:18999/download.php?manifest=1' > "$html"
grep -q '044.0.0.0-a2' "$html"
printf 'not an installer' > "$fake";head -c 2048 /dev/zero >> "$fake"
md5=$(md5sum "$fake" | awk '{print $1}')
printf '%s\n' "$md5" > "$checksum_file"
curl -fsS -b "$cookies" -F "csrf=$csrf" -F 'action=upload' -F "installer=@$fake;filename=evil.php" -F "version_file=@$version_file;filename=version.txt" -F "md5_file=@$checksum_file;filename=MD5.txt" http://127.0.0.1:18999/releases.php > "$html"
grep -q 'فایل انتخاب‌شده اجرایی ویندوز نیست' "$html"
curl -fsS http://127.0.0.1:18999/download.php > "$fake";cmp "$fake" "$downloaded"
curl -fsS -b "$cookies" "http://127.0.0.1:18999/admin.php?device=$device&delete=1" > "$html";grep -q 'تأیید می‌کنید' "$html"
curl -fsS -b "$cookies" -X POST -d "csrf=$csrf&action=delete_device&device=$device" http://127.0.0.1:18999/admin.php > "$html"
[[ $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT COUNT(*) FROM execution_events') == 0 ]]
new=$(curl -fsS -H 'Content-Type: application/json' --data "$request" http://127.0.0.1:18999/api.php)
[[ "$new" == *'"status":"pending"'* ]]
# The manual code is stored but cannot approve a pending record without an administrator.
export REQUEST_JSON="$request" MANUAL_TOKEN="$approved_token"
manual_request=$(python3 - <<'PYTEST'
import os,json
r=json.loads(os.environ['REQUEST_JSON']);r['manualToken']=os.environ['MANUAL_TOKEN'];print(json.dumps(r))
PYTEST
)
manual_reply=$(curl -fsS -H 'Content-Type: application/json' --data "$manual_request" http://127.0.0.1:18999/api.php)
[[ "$manual_reply" == *'"status":"pending"'* ]]
[[ $(mysql -h 127.0.0.1 -uroot -ptest-only-password -N -B jacquard_test -e 'SELECT status FROM devices') == pending ]]
mysql -h 127.0.0.1 -uroot -ptest-only-password jacquard_test -e "UPDATE devices SET status='blocked'"
manual_reply=$(curl -fsS -H 'Content-Type: application/json' --data "$manual_request" http://127.0.0.1:18999/api.php)
[[ "$manual_reply" == *'"status":"blocked"'* ]]

rm -f "$cookies" "$html" "$fake" "$downloaded" "$version_file"
echo 'Website API smoke tests passed.'
