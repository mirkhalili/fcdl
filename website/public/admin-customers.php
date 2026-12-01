<?php
declare(strict_types=1);
require __DIR__.'/_lib/bootstrap.php';
require_once __DIR__.'/_lib/jalali.php';
require_once __DIR__.'/_lib/site-layout.php';
require_once __DIR__.'/_lib/admin-auth.php';
start_admin_session($config);
header('Cache-Control: no-store');
$account=jacquard_admin_current($db,$config);
if(!jacquard_admin_can($account,'customers')) {http_response_code(403);exit('Forbidden.');}
if($_SERVER['REQUEST_METHOD']==='POST') {
    if(!isset($_POST['csrf'])||!is_string($_POST['csrf'])||!hash_equals($_SESSION['csrf'],$_POST['csrf'])) {http_response_code(403);exit('Invalid request.');}
    if(($_POST['action']??'')==='logout') {jacquard_admin_forget_session();header('Location: admin.php');exit;}
    http_response_code(400);exit('Invalid action.');
}

$search=$_GET['q']??'';$error='';
if(!is_string($search))$search='';
if(jacquard_utf8_length($search)>120){$search='';$error='عبارت جست‌وجو حداکثر ۱۲۰ نویسه است.';}
$search=trim($search);
$filter=$_GET['status']??'all';
if(!is_string($filter)||!in_array($filter,['all','pending','approved','expired','blocked'],true))$filter='all';
$stats=$db->query("SELECT COUNT(*) AS total,SUM(customer_name<>'') AS named,SUM(status='approved' AND (expires_at IS NULL OR expires_at>UTC_TIMESTAMP())) AS active,SUM(status='pending') AS pending,SUM(status='blocked' OR (status='approved' AND expires_at IS NOT NULL AND expires_at<=UTC_TIMESTAMP())) AS unavailable FROM devices")->fetch(PDO::FETCH_ASSOC)?:[];
foreach(['total','named','active','pending','unavailable'] as $key)$stats[$key]=(int)($stats[$key]??0);
$where=[];$params=[];
if($filter==='expired')$where[]="d.status='approved' AND d.expires_at IS NOT NULL AND d.expires_at<=UTC_TIMESTAMP()";
elseif($filter!=='all'){$where[]='d.status=?';$params[]=$filter;}
if($search!==''){$where[]='(d.customer_name LIKE ? OR d.phone LIKE ? OR d.city LIKE ? OR d.device_hash LIKE ?)';$like='%'.$search.'%';array_push($params,$like,$like,$like,$like);}
$sql='SELECT d.device_hash,d.status,d.expires_at,d.customer_name,d.phone,d.city,d.created_at,(SELECT MAX(i.last_seen) FROM installations i WHERE i.device_hash=d.device_hash) AS last_seen,(SELECT COUNT(*) FROM installations i WHERE i.device_hash=d.device_hash) AS installations_count FROM devices d';
if($where)$sql.=' WHERE '.implode(' AND ',$where);
$sql.=' ORDER BY COALESCE(last_seen,d.created_at) DESC LIMIT 300';
$stmt=$db->prepare($sql);$stmt->execute($params);$items=$stmt->fetchAll(PDO::FETCH_ASSOC);
$labels=['pending'=>'در انتظار بررسی','approved'=>'تأییدشده','blocked'=>'مسدود'];
$statusLabels=['all'=>'همهٔ پرونده‌ها','pending'=>'در انتظار بررسی','approved'=>'تأییدشده','expired'=>'مجوز منقضی','blocked'=>'مسدود'];
$roleLabels=['owner'=>'مالک سامانه','admin'=>'مدیر'];
?><!doctype html><html lang="fa" dir="rtl"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="theme-color" content="#F4F6FA"><title>مشتریان و مجوزها | Jacquard Studio</title><link rel="icon" type="image/png" href="assets/jacquard-mark.png"><link rel="stylesheet" href="assets/style.css"><script src="assets/admin.js" defer></script></head><body><div class="site-shell admin-shell">
<?php jacquard_site_header('admin',true,is_string($_SESSION['csrf']??null)?$_SESSION['csrf']:null); ?>
<?php jacquard_admin_menu('customers',$account); ?>
<main class="admin-main admin-customers-main">
 <div class="admin-title"><div><span class="eyebrow">مدیریت کاربران برنامه</span><h1>مشتریان و مجوزها<span class="dot">.</span></h1><p>درخواست‌ها، اطلاعات تماس و وضعیت مجوز هر دستگاه را یک‌جا مرور کنید.</p></div><span class="badge">● &nbsp; <?=esc($roleLabels[$account['role']]??'مدیریت')?> </span></div>
 <p class="notice customer-model-note">هر پرونده به یک شناسهٔ دستگاه/مجوز متصل است؛ اگر مشتری چند دستگاه دارد، چند ردیف می‌بیند. حساب ورود عمومی یا رمز جداگانه برای مشتریان تعریف نشده است. ویرایش نام، تلفن، شهر، یادداشت، کد و تاریخ اعتبار از پیوند «مدیریت پرونده» انجام می‌شود.</p>
 <?php if($error):?><p class="alert"><?=esc($error)?></p><?php endif;?>
 <section class="customer-stats" aria-label="آمار مشتریان و مجوزها"><article><span>پرونده‌های دستگاه</span><strong><?=esc((string)($stats['total']??0))?></strong></article><article><span>دارای نام تماس</span><strong><?=esc((string)($stats['named']??0))?></strong></article><article><span>مجوز معتبر اکنون</span><strong><?=esc((string)($stats['active']??0))?></strong></article><article><span>در انتظار بررسی</span><strong><?=esc((string)($stats['pending']??0))?></strong></article><article><span>مسدود یا منقضی</span><strong><?=esc((string)($stats['unavailable']??0))?></strong></article></section>
 <section class="table-card customer-list-card"><div class="table-heading"><div><span class="eyebrow">فهرست مجوزها</span><h2>پرونده‌های مشتری</h2></div><span>حداکثر ۳۰۰ مورد در هر نتیجه</span></div>
  <form method="get" class="customer-filter-form"><label>جست‌وجو <input name="q" maxlength="120" value="<?=esc($search)?>" placeholder="نام، تلفن، شهر یا شناسهٔ دستگاه" autocomplete="off"></label><label>وضعیت <select name="status"><?php foreach($statusLabels as $key=>$label):?><option value="<?=esc($key)?>" <?=$filter===$key?'selected':''?>><?=esc($label)?></option><?php endforeach;?></select></label><button class="button button-primary" type="submit">جست‌وجو</button><?php if($search!==''||$filter!=='all'):?><a class="button button-secondary" href="admin-customers.php">پاک‌کردن فیلتر</a><?php endif;?></form>
  <div class="table-scroll"><table class="customer-table"><thead><tr><th>مشتری</th><th>تماس</th><th>دستگاه و وضعیت</th><th>اتصال / نصب</th><th>مدیریت</th></tr></thead><tbody><?php foreach($items as $item):$expired=$item['status']==='approved'&&$item['expires_at']!==null&&(new DateTimeImmutable($item['expires_at'],new DateTimeZone('UTC')))->getTimestamp()<=time();$statusText=$expired?'منقضی':($labels[$item['status']]??'نامشخص');?><tr><td><strong><?=esc($item['customer_name']!==''?$item['customer_name']:'نام ثبت نشده')?></strong><br><small><?=esc($item['city']!==''?$item['city']:'شهر ثبت نشده')?></small></td><td><?=esc($item['phone']!==''?$item['phone']:'—')?></td><td><code class="customer-device-id"><?=esc($item['device_hash'])?></code><br><span class="status <?=($item['status']==='blocked'||$expired)?'status-disabled':''?>"><?=esc($statusText)?></span><small class="customer-expiry"><?php if($item['expires_at']):?>تا <?=esc(jacquard_format_jalali_date((new DateTimeImmutable($item['expires_at'],new DateTimeZone('UTC')))->modify('-1 day')))?><span> · UTC</span><?php else:?>بدون تاریخ پایان<?php endif;?></small></td><td><?=esc(jacquard_format_jalali_date($item['last_seen']??null,true))?><br><small><?=esc((string)$item['installations_count'])?> نصب ثبت‌شده</small></td><td><a class="customer-manage-link" href="admin.php?device=<?=esc($item['device_hash'])?>">مدیریت پرونده ←</a></td></tr><?php endforeach;?></tbody></table><?php if(!$items):?><p class="empty">برای این فیلتر پرونده‌ای پیدا نشد. درخواست تازه پس از ثبت رضایت‌مندانه در برنامه اینجا ظاهر می‌شود.</p><?php endif;?></div>
 </section>
 <p class="notice customer-data-note">اطلاعات مشتری از درخواست فعال‌سازی برنامه یا مدیریت همین دستگاه ثبت می‌شود. گزارش‌های اجرای برنامه گزینهٔ رضایت جداگانه دارند؛ نمایش این صفحه مجوز ارسال گزارش یا افزودن خودکار دستگاه نیست.</p>
</main><?php jacquard_site_footer(); ?></div></body></html>
