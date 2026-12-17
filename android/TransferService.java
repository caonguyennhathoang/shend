package app.neardrop;
import android.app.*;import android.content.*;import android.os.*;import android.net.wifi.WifiManager;import java.util.*;
public class TransferService extends Service {
 static MainActivity.Engine engine;WifiManager.MulticastLock multicast;Handler handler=new Handler(Looper.getMainLooper());HashSet<String> notified=new HashSet<>();
 static synchronized MainActivity.Engine ensure(Context context)throws Exception{if(engine==null){engine=new MainActivity.Engine(context.getApplicationContext());engine.start();}return engine;}
 @Override public void onCreate(){super.onCreate();NotificationManager manager=getSystemService(NotificationManager.class);manager.createNotificationChannel(new NotificationChannel("neardrop","NearDrop",NotificationManager.IMPORTANCE_DEFAULT));
  PendingIntent open=PendingIntent.getActivity(this,0,new Intent(this,MainActivity.class),PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
  Intent stop=new Intent(this,TransferService.class).setAction("stop");PendingIntent end=PendingIntent.getService(this,1,stop,PendingIntent.FLAG_IMMUTABLE);
  Notification notification=new Notification.Builder(this,"neardrop").setSmallIcon(android.R.drawable.stat_sys_download).setContentTitle("NearDrop đang chờ nhận").setContentText("Chạm để mở. Bạn có thể dừng khi không dùng.").setContentIntent(open).setOngoing(true).addAction(new Notification.Action.Builder(null,"Dừng",end).build()).build();startForeground(1,notification);
  try{ensure(this);WifiManager wifi=(WifiManager)getApplicationContext().getSystemService(WIFI_SERVICE);multicast=wifi.createMulticastLock("NearDrop background");multicast.setReferenceCounted(false);multicast.acquire();}catch(Exception e){stopSelf();return;}
  for(MainActivity.Transfer t:engine.transfers.values())notified.add(t.id+t.status);
  handler.post(new Runnable(){public void run(){if(engine==null)return;for(MainActivity.Transfer t:engine.transfers.values()){if(t.direction.equals("in")&&(t.status.equals("waiting")||t.status.equals("completed"))&&notified.add(t.id+t.status)){manager.notify(t.id.hashCode(),new Notification.Builder(TransferService.this,"neardrop").setSmallIcon(android.R.drawable.stat_sys_download_done).setContentTitle(t.status.equals("waiting")?"Yêu cầu nhận file":"Đã nhận file").setContentText(t.deviceName+" · "+t.files.size()+" file").setContentIntent(open).setAutoCancel(true).build());}}handler.postDelayed(this,2000);}});
 }
 @Override public int onStartCommand(Intent intent,int flags,int id){if(intent!=null&&"stop".equals(intent.getAction())){stopSelf();return START_NOT_STICKY;}return START_NOT_STICKY;}
 @Override public android.os.IBinder onBind(Intent intent){return null;}
 @Override public void onDestroy(){handler.removeCallbacksAndMessages(null);if(engine!=null){engine.close();engine=null;}if(multicast!=null&&multicast.isHeld())multicast.release();super.onDestroy();}
}
