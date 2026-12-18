package app.neardrop;
import android.app.*;
import android.content.*;
import android.content.pm.ServiceInfo;
import android.os.*;
import android.net.*;
import android.net.wifi.WifiManager;
import java.util.*;

public class TransferService extends Service {
 static volatile MainActivity.Engine engine;
 WifiManager.MulticastLock multicast;
 ConnectivityManager connectivity;
 ConnectivityManager.NetworkCallback networks;
 final Handler handler=new Handler(Looper.getMainLooper());
 final HashSet<String> notified=new HashSet<>();
 boolean ready;
 static synchronized MainActivity.Engine ensure(Context context)throws Exception{
   if(engine==null||!engine.running){
     MainActivity.Engine next=new MainActivity.Engine(context.getApplicationContext());
     try{next.start();engine=next;}catch(Exception error){next.close();throw error;}
   }
   return engine;
 }
 @Override public void onCreate(){
   super.onCreate();
   NotificationManager manager=getSystemService(NotificationManager.class);
   manager.createNotificationChannel(new NotificationChannel("neardrop","Shend",NotificationManager.IMPORTANCE_DEFAULT));
   PendingIntent open=PendingIntent.getActivity(this,0,new Intent(this,MainActivity.class),PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
   PendingIntent end=PendingIntent.getService(this,1,new Intent(this,TransferService.class).setAction("stop"),PendingIntent.FLAG_IMMUTABLE);
   Notification notification=new Notification.Builder(this,"neardrop").setSmallIcon(android.R.drawable.stat_sys_download)
     .setContentTitle("Shend đang chờ nhận").setContentText("Chạm để mở. Bạn có thể dừng khi không dùng.")
     .setContentIntent(open).setOngoing(true).addAction(new Notification.Action.Builder(null,"Dừng",end).build()).build();
   startForeground(1,notification,ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE);
   try{
     ensure(this);
     WifiManager wifi=(WifiManager)getApplicationContext().getSystemService(WIFI_SERVICE);
     if(wifi!=null){multicast=wifi.createMulticastLock("Shend discovery");multicast.setReferenceCounted(false);multicast.acquire();}
     connectivity=getSystemService(ConnectivityManager.class);
     networks=new ConnectivityManager.NetworkCallback(){
       @Override public void onAvailable(Network network){MainActivity.Engine current=engine;if(current!=null)current.refreshDiscoveryNetwork(network);}
       @Override public void onLinkPropertiesChanged(Network network,LinkProperties properties){MainActivity.Engine current=engine;if(current!=null)current.refreshDiscoveryNetwork(network);}
     };
     connectivity.registerNetworkCallback(new NetworkRequest.Builder().addTransportType(NetworkCapabilities.TRANSPORT_WIFI).build(),networks);
     ready=true;
   }catch(Exception error){
     android.util.Log.e("Shend","Cannot start background receiving",error);
     if(engine!=null)engine.notice="Không chạy nền được: "+error.getClass().getSimpleName();
     stopSelf();return;
   }
   if(engine.chats!=null)for(org.json.JSONObject m:engine.chats.snapshot())notified.add("chat:"+m.optString("id"));
   for(MainActivity.Transfer t:engine.transfers.values())if(!t.status.equals("waiting"))notified.add(t.id+t.status);
   handler.post(new Runnable(){public void run(){
     MainActivity.Engine current=engine;if(current==null||!ready)return;
     for(MainActivity.Transfer t:current.transfers.values()){
       if(t.direction.equals("in")&&(t.status.equals("waiting")||t.status.equals("completed"))&&notified.add(t.id+t.status)){
         manager.notify(t.id.hashCode(),new Notification.Builder(TransferService.this,"neardrop")
           .setSmallIcon(android.R.drawable.stat_sys_download_done).setContentTitle(t.status.equals("waiting")?"Yêu cầu nhận file":"Đã nhận file")
           .setContentText(t.deviceName+" · "+t.files.size()+" file").setContentIntent(open).setAutoCancel(true).build());
       }
     }
     if(current.chats!=null)for(org.json.JSONObject m:current.chats.snapshot()){
       if(m.optString("direction").equals("in")&&notified.add("chat:"+m.optString("id"))){
         manager.notify(m.optString("id").hashCode(),new Notification.Builder(TransferService.this,"neardrop").setSmallIcon(android.R.drawable.stat_notify_chat).setContentTitle("Tin nhắn từ "+m.optString("peerName")).setContentText("Chạm để mở Chat trong Shend").setContentIntent(open).setAutoCancel(true).build());
       }
     }
     if(notified.size()>400){HashSet<String> live=new HashSet<>();for(MainActivity.Transfer t:current.transfers.values()){live.add(t.id+"waiting");live.add(t.id+"completed");}if(current.chats!=null)for(org.json.JSONObject m:current.chats.snapshot())live.add("chat:"+m.optString("id"));notified.retainAll(live);}
     handler.postDelayed(this,2000);
   }});
 }
 @Override public int onStartCommand(Intent intent,int flags,int id){
   if(intent!=null&&"stop".equals(intent.getAction())){ready=false;stopSelf();return START_NOT_STICKY;}
   return ready?START_STICKY:START_NOT_STICKY;
 }
 @Override public IBinder onBind(Intent intent){return null;}
 @Override public void onDestroy(){
   ready=false;handler.removeCallbacksAndMessages(null);
   if(connectivity!=null&&networks!=null)try{connectivity.unregisterNetworkCallback(networks);}catch(Exception ignored){}
   synchronized(TransferService.class){if(engine!=null){engine.close();engine=null;}}
   if(multicast!=null&&multicast.isHeld())multicast.release();
   super.onDestroy();
 }
}
