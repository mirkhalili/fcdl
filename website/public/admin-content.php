<?php
declare(strict_types=1);
require __DIR__.'/_lib/bootstrap.php';
require_once __DIR__.'/_lib/site-layout.php';
require_once __DIR__.'/_lib/admin-auth.php';
require_once __DIR__.'/_lib/content-store.php';
start_admin_session($config);
header('Cache-Control: no-store');
$account=jacquard_admin_current($db,$config);
if(!jacquard_admin_can($account,'content')) {http_response_code(403);exit('Forbidden.');}
$error='';$message=is_string($_SESSION['content_notice']??null)?$_SESSION['content_notice']:'';unset($_SESSION['content_notice']);
$pages=jacquard_site_content_pages();

function jacquard_content_field(string $key,int $max,bool $required=false): ?string
{
    $value=$_POST[$key]??'';
    if(!is_string($value)||jacquard_utf8_length($value)>$max||!preg_match('//u',$value)||preg_match('/[\x00-\x08\x0b\x0c\x0e-\x1f\x7f]/',$value))return null;
    $value=trim($value);
    return $required&&$value===''?null:$value;
}

if($_SERVER['REQUEST_METHOD']==='POST') {
    if(!isset($_POST['csrf'])||!is_string($_POST['csrf'])||!hash_equals($_SESSION['csrf'],$_POST['csrf'])){http_response_code(403);exit('Invalid request.');}
    $action=$_POST['action']??'';
    if($action==='logout'){jacquard_admin_forget_session();header('Location: admin.php');exit;}
    if($action==='delete_content') {
        $id=$_POST['id']??'';
        if(!is_string($id)||!ctype_digit($id)||(int)$id<1){http_response_code(400);exit('Invalid content id.');}
        $stmt=$db->prepare('SELECT image_path FROM site_content WHERE id=?');$stmt->execute([(int)$id]);$image=$stmt->fetchColumn();
        $stmt=$db->prepare('DELETE FROM site_content WHERE id=?');$stmt->execute([(int)$id]);
        jacquard_delete_site_content_image(is_string($image)?$image:null);
        $_SESSION['content_notice']='بلوک محتوا حذف شد.';header('Location: admin-content.php');exit;
    }
    if($action!=='save_content'){http_response_code(400);exit('Invalid action.');}

    $id=$_POST['id']??'';$isNew=$id==='';
    if(!$isNew&&(!is_string($id)||!ctype_digit($id)||(int)$id<1)){http_response_code(400);exit('Invalid content id.');}
    $page=$_POST['page_key']??'';$title=jacquard_content_field('title',160,true);$summary=jacquard_content_field('summary',500);$body=jacquard_content_field('body',12000,true);
    $linkLabel=jacquard_content_field('link_label',80);$linkUrl=jacquard_content_field('link_url',512);$sortRaw=$_POST['sort_order']??'100';$published=($_POST['is_published']??'')==='1'?1:0;
    $sort=is_string($sortRaw)&&preg_match('/\A\d{1,4}\z/D',$sortRaw)===1?(int)$sortRaw:-1;
    if(!is_string($page)||!array_key_exists($page,$pages)||$title===null||$summary===null||$body===null||$linkLabel===null||$linkUrl===null||$sort<0||$sort>9999) $error='عنوان، توضیح، صفحه، لینک یا ترتیب محتوا معتبر نیست.';
    elseif(($linkLabel==='' xor $linkUrl==='')||!jacquard_valid_site_content_link($linkUrl)) $error='برای لینک، هم متن و هم نشانی معتبر وارد کنید؛ فقط HTTPS یا مسیر داخلی پذیرفته می‌شود.';

    $existing=null;
    if(!$error&&!$isNew){$stmt=$db->prepare('SELECT * FROM site_content WHERE id=?');$stmt->execute([(int)$id]);$existing=$stmt->fetch(PDO::FETCH_ASSOC)?:null;if(!$existing)$error='بلوک محتوا پیدا نشد.';}
    $imagePath=is_array($existing)&&is_string($existing['image_path']??null)?$existing['image_path']:null;
    if(!$error&&isset($_POST['remove_image'])&&$_POST['remove_image']==='1')$imagePath=null;
    $newImage=null;
    if(!$error){try{$newImage=jacquard_store_site_content_image($_FILES['image_file']??['error'=>UPLOAD_ERR_NO_FILE]);if($newImage!==null)$imagePath=$newImage;}catch(RuntimeException $e){$error=$e->getMessage();}}
    if(!$error){
        try {
            if($isNew){$stmt=$db->prepare('INSERT INTO site_content(page_key,title,summary,body,image_path,link_label,link_url,sort_order,is_published,created_at,updated_at) VALUES(?,?,?,?,?,?,?,?,?,UTC_TIMESTAMP(),UTC_TIMESTAMP())');$stmt->execute([$page,$title,$summary,$body,$imagePath,$linkLabel!==''?$linkLabel:null,$linkUrl!==''?$linkUrl:null,$sort,$published]);$savedId=(int)$db->lastInsertId();}
            else {$savedId=(int)$id;$stmt=$db->prepare('UPDATE site_content SET page_key=?,title=?,summary=?,body=?,image_path=?,link_label=?,link_url=?,sort_order=?,is_published=?,updated_at=UTC_TIMESTAMP() WHERE id=?');$stmt->execute([$page,$title,$summary,$body,$imagePath,$linkLabel!==''?$linkLabel:null,$linkUrl!==''?$linkUrl:null,$sort,$published,$savedId]);}
            if($existing&&is_string($existing['image_path']??null)&&$existing['image_path']!==$imagePath)jacquard_delete_site_content_image($existing['image_path']);
            $_SESSION['content_notice']=$isNew?'بلوک محتوا ساخته شد.':'تغییرهای محتوا ذخیره شد.';header('Location: admin-content.php?edit='.$savedId);exit;
        } catch(PDOException $e) {if($newImage!==null)jacquard_delete_site_content_image($newImage);error_log('Jacquard site content update failed');$error='ذخیرهٔ محتوا انجام نشد؛ تنظیم پایگاه داده را بررسی کنید.';}
    }
}

$editId=$_GET['edit']??'';$editing=null;
if(is_string($editId)&&ctype_digit($editId)&&(int)$editId>0){$stmt=$db->prepare('SELECT * FROM site_content WHERE id=?');$stmt->execute([(int)$editId]);$editing=$stmt->fetch(PDO::FETCH_ASSOC)?:null;}
$items=$db->query('SELECT id,page_key,title,summary,body,image_path,link_label,link_url,sort_order,is_published,updated_at FROM site_content ORDER BY page_key,sort_order,id LIMIT 300')->fetchAll(PDO::FETCH_ASSOC);
$escape=static fn(?string $value):string=>esc($value??'');
?><!doctype html><html lang="fa" dir="rtl"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="theme-color" content="#F4F6FA"><title>محتوای سایت | Jacquard Studio</title><link rel="icon" type="image/png" href="assets/jacquard-mark.png"><link rel="stylesheet" href="assets/style.css"><script src="assets/admin.js" defer></script></head><body><div class="site-shell admin-shell">
<?php jacquard_site_header('admin',true,is_string($_SESSION['csrf']??null)?$_SESSION['csrf']:null); ?>
<?php jacquard_admin_menu('content',$account); ?>
<main class="admin-main admin-content-main">
 <div class="admin-title"><div><span class="eyebrow">مدیریت محتوای عمومی</span><h1>محتوای سایت<span class="dot">.</span></h1><p>بلوک‌های متنی و تصویری صفحهٔ اصلی و راهنمای ماژول‌ها را ویرایش، مرتب یا منتشر کنید.</p></div><span class="badge">● &nbsp; ویرایش امن</span></div>
 <?php if($message):?><p class="notice"><?=esc($message)?></p><?php endif;?><?php if($error):?><p class="alert"><?=esc($error)?></p><?php endif;?>
 <section class="table-card content-editor"><div class="table-heading"><div><span class="eyebrow"><?= $editing?'ویرایش بلوک':'بلوک تازه' ?></span><h2><?= $editing?'به‌روزرسانی محتوا':'افزودن محتوا به سایت' ?></h2></div><a href="admin-content.php">+ محتوای تازه</a></div>
  <p class="content-safety-note">فقط متن ساده پذیرفته می‌شود و هنگام نمایش به‌صورت امن escape می‌شود؛ HTML و JavaScript اجرا نمی‌شوند. تصویر اختیاری و از نوع PNG/JPEG/WebP است.</p>
  <form method="post" enctype="multipart/form-data" class="admin-content-form"><input type="hidden" name="csrf" value="<?=esc($_SESSION['csrf'])?>"><input type="hidden" name="action" value="save_content"><input type="hidden" name="id" value="<?=esc($editing?(string)$editing['id']:'')?>">
   <label>صفحهٔ مقصد <select name="page_key" required><?php foreach($pages as $key=>$label):?><option value="<?=esc($key)?>" <?=($editing['page_key']??'home')===$key?'selected':''?>><?=esc($label)?></option><?php endforeach;?></select></label>
   <label>عنوان <input name="title" maxlength="160" required value="<?= $escape($editing['title']??'') ?>"></label>
   <label class="content-summary-field">خلاصه <textarea name="summary" maxlength="500" rows="2" placeholder="یک توضیح کوتاه برای کارت"><?= $escape($editing['summary']??'') ?></textarea></label>
   <label class="content-body-field">متن کامل <textarea name="body" maxlength="12000" rows="7" required placeholder="متن ساده؛ هر خط با حفظ فاصله نمایش داده می‌شود."><?= $escape($editing['body']??'') ?></textarea><small>حداکثر ۱۲٬۰۰۰ نویسه؛ متن با حفظ خط‌های جدید نمایش داده می‌شود.</small></label>
   <label>متن پیوند (اختیاری) <input name="link_label" maxlength="80" value="<?= $escape($editing['link_label']??'') ?>"></label>
   <label>نشانی پیوند (اختیاری) <input name="link_url" maxlength="512" dir="ltr" placeholder="modules.php یا https://…" value="<?= $escape($editing['link_url']??'') ?>"><small>فقط مسیر داخلی، anchor یا نشانی HTTPS مجاز است.</small></label>
   <label>تصویر (اختیاری) <input type="file" name="image_file" accept=".png,.jpg,.jpeg,.webp,image/png,image/jpeg,image/webp"><small>PNG/JPEG/WebP؛ حداکثر ۵ مگابایت، ضلع ۴۰۹۶ پیکسل و ۱۶ مگاپیکسل.</small></label>
   <?php if($editing&&jacquard_site_content_image_url($editing['image_path']??null)):?><div class="content-current-image"><img src="<?=esc($editing['image_path'])?>" alt="تصویر فعلی محتوا"><label><input type="checkbox" name="remove_image" value="1"> حذف تصویر فعلی</label></div><?php endif;?>
   <label>ترتیب نمایش <input name="sort_order" inputmode="numeric" type="number" min="0" max="9999" value="<?=esc((string)($editing['sort_order']??100))?>"></label>
   <label class="admin-active-toggle"><input type="checkbox" name="is_published" value="1" <?=!$editing||(int)$editing['is_published']===1?'checked':''?>> انتشار عمومی</label>
   <button class="button button-primary" type="submit"><?= $editing?'ذخیره تغییرها':'افزودن بلوک محتوا' ?> <span aria-hidden="true">↙</span></button>
  </form>
 </section>
 <section class="table-card"><div class="table-heading"><div><span class="eyebrow">محتوای ذخیره‌شده</span><h2>بلوک‌ها و وضعیت انتشار</h2></div><span><?=count($items)?> مورد</span></div><div class="table-scroll"><table class="content-table"><thead><tr><th>عنوان و صفحه</th><th>وضعیت</th><th>ترتیب</th><th>به‌روزرسانی UTC</th><th>مدیریت</th></tr></thead><tbody><?php foreach($items as $item):?><tr><td><strong><?=esc($item['title'])?></strong><br><small><?=esc($pages[$item['page_key']]??'')?></small><?php if($item['summary']!==''):?><br><small><?=esc($item['summary'])?></small><?php endif;?></td><td><span class="status <?=((int)$item['is_published']===1)?'':'status-disabled'?>"><?=((int)$item['is_published']===1)?'منتشر':'پیش‌نویس'?></span></td><td><?=esc((string)$item['sort_order'])?></td><td><?=esc($item['updated_at'])?></td><td class="admin-user-actions"><a href="?edit=<?=esc((string)$item['id'])?>">ویرایش</a><form method="post" data-confirm="این بلوک محتوا و تصویر بارگذاری‌شدهٔ آن حذف شود؟"><input type="hidden" name="csrf" value="<?=esc($_SESSION['csrf'])?>"><input type="hidden" name="action" value="delete_content"><input type="hidden" name="id" value="<?=esc((string)$item['id'])?>"><button type="submit">حذف</button></form></td></tr><?php endforeach;?></tbody></table><?php if(!$items):?><p class="empty">هنوز محتوایی ساخته نشده است؛ از فرم بالا نخستین بلوک را اضافه کنید.</p><?php endif;?></div></section>
 <p class="notice">محتوای عمومی فقط در صورت انتخاب «انتشار عمومی» نمایش داده می‌شود. ویرایش و انتشار این بلوک‌ها متن ثابت راهنمای برنامه یا معرفی فنی ماژول‌ها را تغییر نمی‌دهد.</p>
</main><?php jacquard_site_footer(); ?></div></body></html>
