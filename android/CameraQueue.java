package app.neardrop;
import android.net.Uri;
import android.util.AtomicFile;
import org.json.*;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.util.*;
import java.util.concurrent.atomic.AtomicBoolean;

/** Durable queue of private photos, with a recipient identity fixed at capture time. */
final class CameraQueue {
 static final int LIMIT=50;
 static final long MAX_BYTES=200L*1024*1024;
 final MainActivity.Engine engine;
 final File directory;
 final AtomicFile storage;
 final List<Job> jobs=new ArrayList<>();
 final AtomicBoolean sending=new AtomicBoolean();
 static class Job {
   String id,file,peerId,peerKey,peerName,status,error="";long created;
   JSONObject json(){return MainActivity.obj("id",id,"file",file,"peerId",peerId,"peerKey",peerKey,"peerName",peerName,"status",status,"error",error,"created",created);}
 }
 CameraQueue(MainActivity.Engine e)throws Exception{
   engine=e;directory=new File(e.activity.getFilesDir(),"camera");directory.mkdirs();storage=new AtomicFile(new File(e.activity.getFilesDir(),"camera-queue.json"));
   if(storage.getBaseFile().exists()){
     if(storage.getBaseFile().length()>2*1024*1024)throw new IOException("Danh sách ảnh chờ quá lớn");
     try(InputStream in=storage.openRead();ByteArrayOutputStream out=new ByteArrayOutputStream()){byte[] b=new byte[4096];int n;while((n=in.read(b))!=-1)out.write(b,0,n);JSONArray list=new JSONArray(out.toString("UTF-8"));for(int i=0;i<list.length();i++){JSONObject o=list.getJSONObject(i);Job j=new Job();j.id=o.getString("id");j.file=o.getString("file");j.peerId=o.getString("peerId");j.peerKey=o.getString("peerKey");j.peerName=o.getString("peerName");j.status=o.getString("status");j.error=o.optString("error");j.created=o.getLong("created");if(!j.file.matches("[a-f0-9]{48}\\.jpg"))continue;if(j.status.equals("sending")){j.status="failed";j.error="Lượt gửi bị gián đoạn. Có thể gửi lại.";}jobs.add(j);}}
   }
 }
 synchronized void checkCapacity()throws IOException{int count=0;long size=0;for(Job j:jobs)if(!j.status.equals("completed")){count++;size+=new File(directory,j.file).length();}if(count>=LIMIT||size>=MAX_BYTES)throw new IOException("Có quá nhiều ảnh chờ. Hãy gửi hoặc xóa ảnh cũ trước.");}
 synchronized Job add(File file,MainActivity.Peer peer,boolean auto)throws Exception{
   checkCapacity();if(!file.getCanonicalFile().getParentFile().equals(directory.getCanonicalFile())||!file.getName().matches("[a-f0-9]{48}\\.jpg"))throw new IOException("Ảnh không hợp lệ");
   Job j=new Job();j.id=MainActivity.random();j.file=file.getName();j.peerId=peer.id;j.peerKey=peer.publicKey;j.peerName=peer.name;j.status=auto?"queued":"draft";j.created=System.currentTimeMillis();jobs.add(0,j);try{save();}catch(Exception error){jobs.remove(j);throw error;}kick();return j;
 }
 synchronized List<Job> snapshot(){return new ArrayList<>(jobs);}
 synchronized void holdForReview(Job j)throws Exception{if(!jobs.contains(j)||j.status.equals("sending")||j.status.equals("completed"))throw new IOException("Ảnh đang gửi hoặc đã gửi xong");j.status="draft";save();}
 synchronized void submit(Job j)throws Exception{if(!jobs.contains(j)||j.status.equals("sending")||j.status.equals("completed"))return;if(!new File(directory,j.file).isFile())throw new IOException("Không còn ảnh đã lưu");j.status="queued";j.error="";save();kick();}
 synchronized void remove(Job j)throws Exception{if(j.status.equals("sending"))throw new IOException("Hãy chờ ảnh đang gửi hoàn tất");if(!jobs.remove(j))return;save();new File(directory,j.file).delete();}
 synchronized void save()throws Exception{
   int completed=0;Iterator<Job> it=jobs.iterator();while(it.hasNext()){Job j=it.next();if(j.status.equals("completed")&&++completed>20)it.remove();}
   JSONArray list=new JSONArray();for(Job j:jobs)list.put(j.json());FileOutputStream out=null;try{out=storage.startWrite();out.write(list.toString().getBytes(StandardCharsets.UTF_8));storage.finishWrite(out);}catch(Exception error){if(out!=null)storage.failWrite(out);throw error;}
 }
 void kick(){synchronized(this){boolean pending=false;for(Job j:jobs)if(j.status.equals("queued")){pending=true;break;}if(!pending)return;}if(!engine.running||!sending.compareAndSet(false,true))return;try{engine.workers.execute(()->{try{drainOne();}finally{sending.set(false);}});}catch(Exception error){sending.set(false);}}
 void drainOne(){
   Job job=null;
   synchronized(this){for(MainActivity.Transfer t:engine.transfers.values())if(t.direction.equals("out")&&(t.status.equals("waiting")||t.status.equals("sending")||t.status.equals("verifying")))return;for(Job j:jobs)if(j.status.equals("queued")){if(job==null||j.created<job.created)job=j;}if(job==null)return;job.status="sending";try{save();}catch(Exception error){job.status="failed";job.error=error.getMessage();return;}}
   try{
     MainActivity.Peer p=engine.checkedRecipient(job.peerId,"");if(!job.peerKey.equals(p.publicKey))throw new IOException("Khóa laptop đã thay đổi. Hãy chọn và đối chiếu lại laptop.");
     File photo=new File(directory,job.file);if(!photo.isFile()||photo.length()==0)throw new IOException("Không đọc được ảnh đã lưu");
     MainActivity.Source source=new MainActivity.Source();source.id=MainActivity.random();source.name="Shend-"+new java.text.SimpleDateFormat("yyyyMMdd-HHmmss-SSS",Locale.ROOT).format(new Date(job.created))+".jpg";source.size=photo.length();source.uri=Uri.fromFile(photo);
     MainActivity.Transfer transfer=engine.createOutgoing(p,Collections.singletonList(source));engine.send(transfer);
     synchronized(this){if(transfer.status.equals("completed")){job.status="completed";job.error="";save();photo.delete();}else{job.status="failed";job.error=transfer.message.isEmpty()?"Chưa gửi được ảnh":transfer.message;save();}}
   }catch(Exception error){synchronized(this){job.status="failed";job.error=error.getMessage()==null?"Chưa gửi được ảnh":error.getMessage();try{save();}catch(Exception ignored){}}}
 }
}
