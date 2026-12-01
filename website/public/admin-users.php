<?php
declare(strict_types=1);
require __DIR__.'/_lib/bootstrap.php';
require_once __DIR__.'/_lib/site-layout.php';
require_once __DIR__.'/_lib/admin-auth.php';
start_admin_session($config);
header('Cache-Control: no-store');
$account=jacquard_admin_current($db,$config);
if(!jacquard_admin_can($account,'users')) {http_response_code(403);exit('Forbidden.');}
$error='';$message=is_string($_SESSION['user_notice']??null)?$_SESSION['user_notice']:'';unset($_SESSION['user_notice']);
$roleLabels=['owner'=>'مالک سامانه','admin'=>'مدیر','editor'=>'ویراستار محتوا'];

function jacquard_admin_post_text(string $key,int $max,bool $required=false): ?string
{
    $value=$_POST[$key] ?? '';
    if(!is_string($value) || !preg_match('//u',$value) || jacquard_utf8_length($value)>$max || preg_match('/[\x00-\x08\x0b\x0c\x0e-\x1f\x7f]/',$value))return null;
    $value=trim($value);
    return $required && $value==='' ? null : $value;
}

if($_SERVER['REQUEST_METHOD']==='POST') {
    if(!isset($_POST['csrf']) || !is_string($_POST['csrf']) || !hash_equals($_SESSION['csrf'],$_POST['csrf'])) {http_response_code(403);exit('Invalid request.');}
    $action=$_POST['action'] ?? '';
    if($action==='logout') {jacquard_admin_forget_session();header('Location: admin.php');exit;}
    if($action==='save_user') {
        $id=$_POST['id'] ?? '';
        $isNew=$id==='';
        if(!$isNew && (!is_string($id) || !ctype_digit($id) || (int)$id<1)){http_response_code(400);exit('Invalid user id.');}
        $username=jacquard_admin_post_text('username',48,true);
        $displayName=jacquard_admin_post_text('display_name',120,true);
        $role=$_POST['role'] ?? '';
        $active=($_POST['is_active'] ?? '')==='1' ? 1 : 0;
        $password=$_POST['password'] ?? '';
        if($username===null || preg_match('/\A[A-Za-z0-9][A-Za-z0-9._-]{2,47}\z/D',$username)!==1 || $displayName===null || !in_array($role,['admin','editor'],true) || !is_string($password) || strlen($password)>1024 || ($password!=='' && !preg_match('//u',$password))) {
            $error='نام کاربری، نام نمایشی، نقش یا رمز واردشده معتبر نیست.';
        } elseif($isNew && strlen($password)<14) {
            $error='برای حساب تازه، رمز باید دست‌کم ۱۴ بایت و حداکثر ۱۰۲۴ بایت باشد.';
        } elseif(!$isNew && $password!=='' && strlen($password)<14) {
            $error='رمز تازه باید دست‌کم ۱۴ بایت باشد؛ برای نگه‌داشتن رمز قبلی، این قسمت را خالی بگذارید.';
        } else {
            $target=null;
            if(!$isNew) {$stmt=$db->prepare('SELECT id,username,role,is_active FROM admin_users WHERE id=?');$stmt->execute([(int)$id]);$target=$stmt->fetch(PDO::FETCH_ASSOC) ?: null;}
            if(!$isNew && !$target) $error='حساب موردنظر پیدا نشد.';
            elseif(!$isNew && $target['role']==='owner' && ((int)$target['is_active']!==$active || $active!==1)) $error='حساب مالک اصلی را نمی‌توان از پنل غیرفعال کرد.';
            elseif(!$isNew && (int)$target['id']===$account['id'] && $active!==1) $error='حساب فعال خودتان را نمی‌توانید غیرفعال کنید.';
            else {
                try {
                    if($isNew) {
                        $stmt=$db->prepare('INSERT INTO admin_users(username,display_name,password_hash,role,is_active,created_at) VALUES(?,?,?,?,?,UTC_TIMESTAMP())');
                        $stmt->execute([$username,$displayName,password_hash($password,PASSWORD_DEFAULT),$role,$active]);
                        $message='حساب پنل ساخته شد. رمز خام ذخیره یا دوباره نمایش داده نمی‌شود.';
                    } else {
                        if($target['role']==='owner' && $username!==$target['username']) {$error='نام کاربری مالک اصلی از تنظیم خصوصی سایت خوانده می‌شود و در پنل تغییر نمی‌کند.';}
                        else {
                            $fields='display_name=?,is_active=?,role=?';$values=[$displayName,$active,$target['role']==='owner'?'owner':$role];
                            if($target['role']!=='owner') {$fields='username=?,'.$fields;array_unshift($values,$username);}
                            if($password!=='' && $target['role']!=='owner') {$fields.=',password_hash=?';$values[]=password_hash($password,PASSWORD_DEFAULT);}
                            $values[]=(int)$id;$stmt=$db->prepare('UPDATE admin_users SET '.$fields.' WHERE id=?');$stmt->execute($values);
                            $message='تغییرهای حساب ذخیره شد.';
                        }
                    }
                    if($error==='') {$_SESSION['user_notice']=$message;header('Location: admin-users.php');exit;}
                } catch(PDOException $e) {
                    if((string)$e->getCode()==='23000')$error='این نام کاربری از قبل ثبت شده است.';
                    else {error_log('Jacquard admin account update failed');$error='ذخیرهٔ حساب انجام نشد؛ تنظیم پایگاه داده را بررسی کنید.';}
                }
            }
        }
    } elseif($action==='delete_user') {
        $id=$_POST['id'] ?? '';
        if(!is_string($id) || !ctype_digit($id) || (int)$id<1){http_response_code(400);exit('Invalid user id.');}
        if((int)$id===$account['id'])$error='حسابی را که اکنون با آن وارد شده‌اید نمی‌توانید حذف کنید.';
        else {
            $stmt=$db->prepare("SELECT role FROM admin_users WHERE id=?");$stmt->execute([(int)$id]);$role=$stmt->fetchColumn();
            if($role===false)$error='حساب موردنظر پیدا نشد.';
            elseif($role==='owner')$error='حساب مالک اصلی حذف‌پذیر نیست.';
            else {$stmt=$db->prepare('DELETE FROM admin_users WHERE id=?');$stmt->execute([(int)$id]);$message='حساب پنل حذف شد.';$_SESSION['user_notice']=$message;header('Location: admin-users.php');exit;}
        }
    } else {http_response_code(400);exit('Invalid action.');}
}

$editId=$_GET['edit'] ?? '';$editing=null;
if(is_string($editId) && ctype_digit($editId) && (int)$editId>0){$stmt=$db->prepare('SELECT id,username,display_name,role,is_active,created_at,last_login FROM admin_users WHERE id=?');$stmt->execute([(int)$editId]);$editing=$stmt->fetch(PDO::FETCH_ASSOC) ?: null;}
$users=$db->query("SELECT id,username,display_name,role,is_active,created_at,last_login FROM admin_users ORDER BY FIELD(role,'owner','admin','editor'),created_at,id")->fetchAll(PDO::FETCH_ASSOC);
?><!doctype html><html lang="fa" dir="rtl"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="theme-color" content="#F4F6FA"><title>کاربران پنل | Jacquard Studio</title><link rel="icon" type="image/png" href="assets/jacquard-mark.png"><link rel="stylesheet" href="assets/style.css"><script src="assets/admin.js" defer></script></head><body><div class="site-shell admin-shell">
<?php jacquard_site_header('admin',true,is_string($_SESSION['csrf']??null)?$_SESSION['csrf']:null); ?>
<?php jacquard_admin_menu('accounts',$account); ?>
<main class="admin-main admin-users-main">
 <div class="admin-title"><div><span class="eyebrow">دسترسی و نقش‌ها</span><h1>کاربران پنل<span class="dot">.</span></h1><p>حساب‌های مدیریتی، نقش و وضعیت ورود را از یک صفحه مدیریت کنید.</p></div><span class="badge">● &nbsp; مالک سامانه</span></div>
 <?php if($message):?><p class="notice"><?=esc($message)?></p><?php endif;?><?php if($error):?><p class="alert"><?=esc($error)?></p><?php endif;?>
 <section class="table-card admin-account-editor"><div class="table-heading"><div><span class="eyebrow"><?= $editing?'ویرایش حساب':'حساب تازه' ?></span><h2><?= $editing?'به‌روزرسانی مشخصات':'تعریف کاربر پنل' ?></h2></div><a href="admin-users.php">+ ایجاد کاربر جدید</a></div>
  <?php if($editing && $editing['role']==='owner'):?><p class="notice">این حساب مالک اصلی است. نام کاربری و رمز آن از `config.php` خوانده می‌شوند؛ برای بازنشانی رمز همان تنظیم خصوصی را به‌روزرسانی کنید.</p><?php endif;?>
  <form method="post" class="admin-user-form"><input type="hidden" name="csrf" value="<?=esc($_SESSION['csrf'])?>"><input type="hidden" name="action" value="save_user"><input type="hidden" name="id" value="<?=esc($editing?(string)$editing['id']:'')?>">
   <label>نام کاربری <input name="username" dir="ltr" maxlength="48" autocomplete="off" required value="<?=esc($editing['username']??'')?>" <?= $editing && $editing['role']==='owner'?'readonly':'' ?>><small>۳ تا ۴۸ نویسهٔ لاتین؛ حرف، عدد، نقطه، خط تیره و زیرخط.</small></label>
   <label>نام نمایشی <input name="display_name" maxlength="120" required value="<?=esc($editing['display_name']??'')?>"></label>
   <label>نقش دسترسی <select name="role" <?= $editing && $editing['role']==='owner'?'disabled':'' ?>><option value="editor" <?=($editing['role']??'editor')==='editor'?'selected':''?>>ویراستار محتوا</option><option value="admin" <?=($editing['role']??'')==='admin'?'selected':''?>>مدیر سامانه</option></select></label>
   <?php if($editing && $editing['role']==='owner'):?><input type="hidden" name="role" value="admin"><input type="hidden" name="is_active" value="1"><?php else:?><label class="admin-active-toggle"><input type="checkbox" name="is_active" value="1" <?=!$editing || (int)$editing['is_active']===1?'checked':''?>> حساب فعال</label><?php endif;?>
   <?php if(!$editing || $editing['role']!=='owner'):?><label class="admin-password-field">رمز <?= $editing?'جدید (اختیاری)':'ورود' ?><input type="password" name="password" autocomplete="new-password" minlength="14" maxlength="1024" <?= $editing?'':'required' ?>><small><?= $editing?'برای تغییر رمز، حداقل ۱۴ بایت وارد کنید؛ خالی گذاشتن رمز قبلی را نگه می‌دارد.':'حداقل ۱۴ بایت؛ رمز فقط به‌صورت hash ذخیره می‌شود.' ?></small></label><?php else:?><p class="admin-password-field password-source-note">رمز این حساب از مقدار <code>admin_hash</code> در فایل خصوصی <code>config.php</code> تأمین می‌شود.</p><?php endif;?>
   <button class="button button-primary" type="submit"><?= $editing?'ذخیرهٔ تغییرها':'ساخت حساب' ?> <span aria-hidden="true">↙</span></button>
  </form>
 </section>
 <section class="table-card"><div class="table-heading"><div><span class="eyebrow">فهرست دسترسی‌ها</span><h2>حساب‌های ثبت‌شده</h2></div><span><?=count($users)?> حساب</span></div><div class="table-scroll"><table class="admin-users-table"><thead><tr><th>نام و کاربری</th><th>نقش</th><th>وضعیت</th><th>آخرین ورود UTC</th><th>مدیریت</th></tr></thead><tbody><?php foreach($users as $user):?><tr><td><strong><?=esc($user['display_name'])?></strong><br><code><?=esc($user['username'])?></code></td><td><span class="role-badge role-<?=esc($user['role'])?>"><?=esc($roleLabels[$user['role']]??'نامشخص')?></span></td><td><span class="status <?=((int)$user['is_active']===1)?'':'status-disabled'?>"><?=((int)$user['is_active']===1)?'فعال':'غیرفعال'?></span></td><td><?=esc($user['last_login']??'—')?></td><td class="admin-user-actions"><a href="?edit=<?=esc((string)$user['id'])?>">ویرایش</a><?php if($user['role']!=='owner' && (int)$user['id']!==$account['id']):?><form method="post" data-confirm="حساب این کاربر حذف شود؟"><input type="hidden" name="csrf" value="<?=esc($_SESSION['csrf'])?>"><input type="hidden" name="action" value="delete_user"><input type="hidden" name="id" value="<?=esc((string)$user['id'])?>"><button type="submit">حذف</button></form><?php endif;?></td></tr><?php endforeach;?></tbody></table></div></section>
 <p class="notice">مالک اصلی را نمی‌توان از پنل حذف یا غیرفعال کرد. مدیر به دستگاه‌ها، انتشار و محتوا دسترسی دارد؛ ویراستار فقط محتوای عمومی را ویرایش می‌کند. حساب غیرفعال در درخواست بعدی از نشست خارج می‌شود.</p>
</main><?php jacquard_site_footer(); ?></div></body></html>
