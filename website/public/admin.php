<?php
declare(strict_types=1);
require __DIR__.'/_lib/bootstrap.php';
require_once __DIR__.'/_lib/jalali.php';
require_once __DIR__.'/_lib/site-layout.php';
require_once __DIR__.'/_lib/admin-auth.php';
start_admin_session($config);
header('Cache-Control: no-store');
$error='';$message='';
$account=jacquard_admin_current($db,$config);$logged=$account!==null;
if($_SERVER['REQUEST_METHOD']==='POST') {
 if (!isset($_POST['csrf']) || !is_string($_POST['csrf']) || !hash_equals($_SESSION['csrf'],$_POST['csrf'])) {http_response_code(403);exit('Invalid request.');}
 $action=$_POST['action'] ?? '';
 if($action==='login') {
  $username=$_POST['username'] ?? null;$password=$_POST['password'] ?? null;
  if(!limit($db,'login:'.hash('sha256',ip()),8,900))$error='تعداد تلاش‌ها بیش از حد مجاز است؛ بعداً دوباره تلاش کنید.';
  elseif(!is_string($username) || !is_string($password))$error='ورود ناموفق بود.';
  else {$authenticated=jacquard_admin_authenticate($db,$config,$username,$password);if($authenticated===null)$error='ورود ناموفق بود.';else {jacquard_admin_begin_session($authenticated,$config);$destination=$authenticated['role']==='editor'?'admin-content.php':'admin.php';header('Location: '.$destination);exit;}}
 } elseif($action==='logout' && $logged) {jacquard_admin_forget_session();header('Location: admin.php');exit;}
 elseif(in_array($action,['save_device','delete_device'],true) && !jacquard_admin_can($account,'devices')) {http_response_code(403);exit('Forbidden.');}
 elseif($action==='save_device' && $logged) {
  $device=$_POST['device'] ?? ''; $status=$_POST['status'] ?? ''; $date=$_POST['expiry'] ?? '';
  if(!is_string($device) || !preg_match('/^[A-F0-9]{64}$/D',$device) || !in_array($status,['pending','approved','blocked'],true) || !is_string($date) || strlen($date)>32) {http_response_code(400);exit('Invalid request.');}
  $values=[];foreach(['customer_name'=>120,'phone'=>60,'city'=>100,'notes'=>500] as $field=>$max){$v=$_POST[$field] ?? '';if(!is_string($v) || jacquard_utf8_length($v)>$max || preg_match('/[\x00-\x1f\x7f]/',$v) || !preg_match('//u',$v)){http_response_code(400);exit('Invalid field.');}$values[]=trim($v);}
  $expiry=null;if($date!==''){$gregorianDate=jacquard_parse_jalali_date($date);$d=$gregorianDate===null?false:DateTimeImmutable::createFromFormat('!Y-m-d',$gregorianDate,new DateTimeZone('UTC'));if(!$d || $d->format('Y-m-d')!==$gregorianDate){http_response_code(400);exit('Invalid Jalali date.');}$expiry=$d->modify('+1 day')->format('Y-m-d H:i:s');}
  $code=$_POST['activation_code'] ?? '';if(!is_string($code) || strlen($code)>4096){http_response_code(400);exit('Invalid code.');}$code=trim($code);if($code!=='' && $status==='pending')$status='approved';
  $s=$db->prepare('SELECT status,activation_code FROM devices WHERE device_hash=?');$s->execute([$device]);$existing=$s->fetch(PDO::FETCH_ASSOC);
  if(!$existing){$error='دستگاه یافت نشد.';}
  elseif($code!=='' && (preg_match('/[\x00-\x1f\x7f]/',$code) || !preg_match('//u',$code))){$error='قالب متن کد قابل ذخیره نیست.';}
  elseif($status==='approved' && $code==='' && empty($existing['activation_code'])){$error='برای فعال‌سازی، کد فعال‌سازی را وارد کنید.';}
  elseif($status==='approved' && $expiry===null){$error='برای فعال‌سازی، تاریخ پایان اعتبار را تعیین کنید.';}
  else {$s=$db->prepare('UPDATE devices SET status=?,expires_at=?,customer_name=?,phone=?,city=?,notes=?,activation_code=? WHERE device_hash=?');$s->execute([$status,$expiry,...$values,$code!==''?$code:$existing['activation_code'],$device]);$message='اطلاعات ذخیره شد. کد در برنامه کاربر بررسی خواهد شد.';}
 } elseif($action==='delete_device' && $logged) {
  $device=$_POST['device'] ?? '';if(!is_string($device) || !preg_match('/^[A-F0-9]{64}$/D',$device)){http_response_code(400);exit('Invalid request.');}
  $s=$db->prepare('DELETE FROM devices WHERE device_hash=?');$s->execute([$device]);$message='دستگاه، نصب‌ها و تاریخچه آن حذف شد. مجوز آفلاین فقط تا پایان مهلت موجود معتبر می‌ماند.';
 }

}
if($logged && !jacquard_admin_can($account,'devices')) {http_response_code(403);exit('Forbidden.');}
$items=[];$stats=['total'=>0,'approved'=>0,'pending'=>0,'blocked'=>0];$detail=null;$events=[];$confirmDelete=false;
$labels=['pending'=>'در انتظار بررسی','approved'=>'فعال','blocked'=>'مسدود'];
if($logged) {
 $stats['total']=(int)$db->query('SELECT COUNT(*) FROM devices')->fetchColumn();
 foreach($db->query('SELECT status,COUNT(*) AS n FROM devices GROUP BY status') as $row)$stats[$row['status']]=(int)$row['n'];
 $items=$db->query('SELECT d.*, (SELECT MAX(i.last_seen) FROM installations i WHERE i.device_hash=d.device_hash) AS last_seen, (SELECT COUNT(*) FROM installations i WHERE i.device_hash=d.device_hash) AS installations_count FROM devices d ORDER BY COALESCE(last_seen,d.created_at) DESC LIMIT 200')->fetchAll(PDO::FETCH_ASSOC);
 $device=$_GET['device'] ?? '';if(is_string($device) && preg_match('/^[A-F0-9]{64}$/D',$device)){
  $s=$db->prepare('SELECT * FROM devices WHERE device_hash=?');$s->execute([$device]);$detail=$s->fetch(PDO::FETCH_ASSOC) ?: null;
  if($detail){$s=$db->prepare('SELECT e.* FROM execution_events e JOIN installations i ON i.id=e.installation_id WHERE i.device_hash=? ORDER BY e.observed_at DESC,e.id DESC LIMIT 500');$s->execute([$device]);$events=$s->fetchAll(PDO::FETCH_ASSOC);$confirmDelete=($_GET['delete'] ?? '')==='1';}
 }
}
?><!doctype html><html lang="fa" dir="rtl"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="theme-color" content="#F4F6FA"><title>پنل مدیریت | Jacquard Studio</title><link rel="icon" type="image/png" href="assets/jacquard-mark.png"><link rel="stylesheet" href="assets/style.css"></head><body><div class="site-shell admin-shell"><?php jacquard_site_header('admin',$logged,is_string($_SESSION['csrf']??null)?$_SESSION['csrf']:null); ?>
<?php if($logged)jacquard_admin_menu('devices',$account);?>
<main class="admin-main"><?php if(!$logged):?><div class="login-card"><span class="eyebrow">مدیریت سامانه</span><h1>خوش آمدید.</h1><p>برای مشاهده درخواست‌ها، رمز مدیریت را وارد کنید.</p><?php if($error):?><p class="alert"><?=esc($error)?></p><?php endif;?><form method="post"><input type="hidden" name="csrf" value="<?=esc($_SESSION['csrf'])?>"><input type="hidden" name="action" value="login"><label for="username">نام کاربری</label><input id="username" type="text" name="username" autocomplete="username" required maxlength="128" dir="ltr"><label for="password">رمز مدیریت</label><input id="password" type="password" name="password" autocomplete="current-password" required maxlength="1024"><button class="button button-primary" type="submit">ورود به پنل ←</button></form><p class="recovery-note">رمز از این صفحه بازیابی نمی‌شود. اگر SSH ندارید، راهنمای cPanel در بستهٔ سایت را دنبال کنید: hash را روی رایانهٔ خود آفلاین بسازید و فقط مقدار <code>admin_hash</code> را با File Manager در تنظیمات خصوصی تغییر دهید. ابزار را در <code>public_html</code> آپلود نکنید.</p></div>
<?php else:?><div class="admin-title"><div><span class="eyebrow">نمای کلی</span><h1>دستگاه‌های شما<span class="dot">.</span></h1><p>آخرین گزارش‌ها و درخواست‌های ثبت‌شده در یک نگاه.</p></div><span class="badge">● &nbsp; پنل مدیریت</span></div><p class="notice">مدت مجوز را با تاریخ پایان تعیین کنید؛ کد در برنامه بررسی می‌شود. مهلت آفلاین حداکثر هفت روز است و لغو در اتصال بعدی اعمال می‌شود. انتشار فایل نصب در بخش جداگانهٔ <a href="releases.php">مدیریت انتشار</a> انجام می‌شود.</p><?php if($message):?><p class="notice"><?=esc($message)?></p><?php endif;?><?php if($error):?><p class="alert"><?=esc($error)?></p><?php endif;?><div class="stats"><article><span>همه دستگاه‌ها</span><strong><?=esc((string)$stats['total'])?></strong></article><article><span>در انتظار بررسی</span><strong><?=esc((string)$stats['pending'])?></strong></article><article><span>تأییدشده (شامل منقضی)</span><strong><?=esc((string)$stats['approved'])?></strong></article><article><span>مسدود در پنل</span><strong><?=esc((string)$stats['blocked'])?></strong></article></div>
<?php if($detail):?><div class="table-card device-detail"><div class="table-heading"><h2>ویرایش دستگاه و تاریخچه اتصال</h2><a href="admin.php">بازگشت به فهرست</a></div><p>شناسه دستگاه: <code><?=esc($detail['device_hash'])?></code></p>
<?php if($confirmDelete):?><p class="notice">حذف، تمام نصب‌ها و تاریخچه این دستگاه را نیز حذف می‌کند. تأیید می‌کنید؟ حذف مجوز آفلاین را فوراً باطل نمی‌کند.</p><form method="post"><input type="hidden" name="csrf" value="<?=esc($_SESSION['csrf'])?>"><input type="hidden" name="action" value="delete_device"><input type="hidden" name="device" value="<?=esc($detail['device_hash'])?>"><button class="button button-primary" type="submit">بله، حذف شود</button> <a href="?device=<?=esc($detail['device_hash'])?>">انصراف</a></form>
<?php else:?>
<form method="post" class="device-form"><input type="hidden" name="csrf" value="<?=esc($_SESSION['csrf'])?>"><input type="hidden" name="action" value="save_device"><input type="hidden" name="device" value="<?=esc($detail['device_hash'])?>">
<label>نام کاربر <input name="customer_name" maxlength="30" value="<?=esc($detail['customer_name'])?>"></label><label>تلفن <input name="phone" maxlength="30" value="<?=esc($detail['phone'])?>"></label><label>شهر <input name="city" maxlength="25" value="<?=esc($detail['city'])?>"></label><label>توضیحات <input name="notes" maxlength="125" value="<?=esc($detail['notes'])?>"></label>
<label class="activation-field">کد فعال‌سازی <textarea name="activation_code" maxlength="4096" rows="4" dir="ltr" placeholder="برای حفظ کد قبلی، مقدار فعلی را بدون تغییر بگذارید" autocomplete="off"><?=esc($detail['activation_code'] ?? '')?></textarea></label>
<label>وضعیت <select name="status"><?php foreach($labels as $value=>$label):?><option value="<?=esc($value)?>" <?=$detail['status']===$value?'selected':''?>><?=esc($label)?></option><?php endforeach;?></select></label>
<?php $expiry=$detail['expires_at'] ? jacquard_format_jalali_date((new DateTimeImmutable($detail['expires_at'],new DateTimeZone('UTC')))->modify('-1 day')) : '';?><label>آخرین روز اعتبار (شمسی) <input type="text" name="expiry" inputmode="numeric" maxlength="10" placeholder="۱۴۰۲/۰۱/۰۱" autocomplete="off" value="<?=esc($expiry)?>"><small>تاریخ شمسی را مانند ۱۴۰۲/۰۱/۰۱ وارد کنید؛ ذخیره‌سازی داخلی به میلادی UTC انجام می‌شود.</small></label><p>تاریخ تعیین‌شده پایان اشتراک است. کد در سایت برای شناسه همین دستگاه ذخیره می‌شود؛ برنامه با استعلام آنلاین آن را دریافت و امضای کد و مجوز سایت را بررسی می‌کند. مهلت آفلاین حداکثر هفت روز است.</p><button class="button button-primary" type="submit">ذخیره تغییرات</button> <a class="delete-link" href="?device=<?=esc($detail['device_hash'])?>&amp;delete=1">حذف دستگاه</a></form>
<h3>تاریخچه اتصال</h3><p>آخرین ۵۰۰ اتصال؛ زمان‌ها UTC هستند. داده‌های قدیمی ممکن است جزئیات سیستم نداشته باشند.</p><div class="table-scroll"><table><thead><tr><th>تاریخ</th><th>IP</th><th>سیستم‌عامل / نسخه</th><th>دستگاه / پردازنده / RAM</th><th>شناسه نصب</th></tr></thead><tbody><?php foreach($events as $event):?><tr><td><?=esc(jacquard_format_jalali_date($event['observed_at'],true))?></td><td><?=esc($event['ip'])?></td><td><?=esc($event['os_version'])?><br><?=esc($event['app_version'])?></td><td><?=esc($event['machine_name'])?><br><?=esc($event['cpu_model'])?> · <?=esc((string)round((float)$event['ram_bytes']/1073741824,1))?> GB</td><td><small><?=esc($event['installation_id'])?></small></td></tr><?php endforeach;?></tbody></table><?php if(!$events):?><p class="empty">اتصالی ثبت نشده است.</p><?php endif;?></div>
<?php endif;?></div><?php endif;?>
<div class="table-card"><div class="table-heading"><h2>دستگاه‌ها</h2><span>حداکثر ۲۰۰ مورد</span></div><div class="table-scroll"><table><thead><tr><th>شناسه دستگاه</th><th>نام کاربر</th><th>تلفن</th><th>شهر</th><th>وضعیت / اعتبار</th><th>آخرین اتصال</th><th>مدیریت</th></tr></thead><tbody><?php foreach($items as $item):?><tr><td><code><?=esc($item['device_hash'])?></code></td><td><?=esc($item['customer_name'])?></td><td><?=esc($item['phone'])?></td><td><?=esc($item['city'])?></td><td><span class="status"><?=esc($item['status']==='approved' && $item['expires_at']!==null && (new DateTimeImmutable($item['expires_at'],new DateTimeZone('UTC')))->getTimestamp()<=time() ? 'منقضی' : ($labels[$item['status']] ?? ''))?></span><br><small><?php if($item['expires_at']):?>تا <?=esc(jacquard_format_jalali_date((new DateTimeImmutable($item['expires_at'],new DateTimeZone('UTC')))->modify('-1 day')))?><?php else:?>بدون تاریخ پایان<?php endif;?></small></td><td><?=esc(jacquard_format_jalali_date($item['last_seen'] ?? null,true))?></td><td><a href="?device=<?=esc($item['device_hash'])?>">ویرایش و جزئیات اتصال</a></td></tr><?php endforeach;?></tbody></table><?php if(!$items):?><p class="empty">هنوز دستگاهی ثبت نشده است.</p><?php endif;?></div></div><?php endif;?></main><?php jacquard_site_footer(); ?></div></body></html>
