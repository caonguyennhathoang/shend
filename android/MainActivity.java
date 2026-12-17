package app.neardrop;

import android.app.*;
import android.os.*;
import android.content.*;
import android.database.Cursor;
import android.net.Uri;
import android.net.wifi.WifiManager;
import android.provider.*;
import android.webkit.*;
import android.view.*;
import android.widget.Toast;
import java.io.*;
import java.util.zip.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.security.*;
import javax.net.ssl.*;
import java.security.cert.X509Certificate;
import android.security.keystore.*;
import javax.security.auth.x500.X500Principal;
import java.math.BigInteger;
import java.security.spec.*;
import android.util.Base64;
import java.util.*;
import java.util.concurrent.*;
import org.json.*;

public class MainActivity extends Activity {
  WebView web; Engine engine; WifiManager.MulticastLock multicast;
  @Override public void onCreate(Bundle saved) {
    super.onCreate(saved);
    getWindow().setStatusBarColor(0xfff7f9fd);getWindow().setNavigationBarColor(0xfff7f9fd);
    getWindow().getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR|View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR);
    getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
    try {
      WifiManager wifi=(WifiManager)getApplicationContext().getSystemService(WIFI_SERVICE);
      if(wifi!=null){multicast=wifi.createMulticastLock("NearDrop discovery");multicast.setReferenceCounted(false);multicast.acquire();}
      Intent service=new Intent(this,TransferService.class);startForegroundService(service);engine=TransferService.ensure(this);
      web=new WebView(this);setContentView(web);web.setBackgroundColor(0xfff7f9fd);
      WebSettings settings=web.getSettings();settings.setJavaScriptEnabled(true);settings.setDomStorageEnabled(true);settings.setAllowFileAccess(false);settings.setAllowContentAccess(false);settings.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
      web.addJavascriptInterface(new Bridge(),"Native");
      web.setWebViewClient(new WebViewClient(){@Override public boolean shouldOverrideUrlLoading(WebView v,WebResourceRequest request){return !request.getUrl().toString().startsWith("http://127.0.0.1:"+engine.uiPort+"/");}});
      web.setWebChromeClient(new WebChromeClient());web.loadUrl("http://127.0.0.1:"+engine.uiPort+"/#key="+engine.key);if(Build.VERSION.SDK_INT>=33&&checkSelfPermission("android.permission.POST_NOTIFICATIONS")!=android.content.pm.PackageManager.PERMISSION_GRANTED)requestPermissions(new String[]{"android.permission.POST_NOTIFICATIONS"},20);receiveShare(getIntent());
    }catch(Exception e){new AlertDialog.Builder(this).setTitle("Không mở được NearDrop").setMessage(e.getMessage()).setPositiveButton("Đóng",(d,w)->finish()).show();}
  }
  class Bridge {
    @JavascriptInterface public void pickFolder(){runOnUiThread(()->startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT_TREE).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION|Intent.FLAG_GRANT_PERSISTABLE_URI_PERMISSION),8));}
    @JavascriptInterface public void destination(){runOnUiThread(()->startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT_TREE).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION|Intent.FLAG_GRANT_WRITE_URI_PERMISSION|Intent.FLAG_GRANT_PERSISTABLE_URI_PERMISSION),9));}
    @JavascriptInterface public void stopBackground(){stopService(new Intent(MainActivity.this,TransferService.class));runOnUiThread(()->finish());}
    @JavascriptInterface public void pickFiles(){runOnUiThread(()->{Intent i=new Intent(Intent.ACTION_OPEN_DOCUMENT);i.setType("*/*");i.addCategory(Intent.CATEGORY_OPENABLE);i.putExtra(Intent.EXTRA_ALLOW_MULTIPLE,true);startActivityForResult(i,7);});}
    @JavascriptInterface public void openFolder(){runOnUiThread(()->{try{Intent i=new Intent(Intent.ACTION_VIEW);i.setDataAndType(Uri.parse("content://com.android.externalstorage.documents/document/primary%3ADownload%2FNearDrop"),"vnd.android.document/directory");i.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);startActivity(i);}catch(Exception e){Toast.makeText(MainActivity.this,"Mở ứng dụng Tệp > Download > NearDrop",Toast.LENGTH_LONG).show();}});}
  }
  @Override protected void onActivityResult(int request,int result,Intent data){super.onActivityResult(request,result,data);if(result!=RESULT_OK||data==null)return;if(request==8||request==9){Uri tree=data.getData();try{getContentResolver().takePersistableUriPermission(tree,data.getFlags()&(Intent.FLAG_GRANT_READ_URI_PERMISSION|Intent.FLAG_GRANT_WRITE_URI_PERMISSION));if(request==9){engine.prefs.edit().putString("destination",tree.toString()).apply();}else engine.workers.execute(()->{try{engine.zipTree(tree);}catch(Exception e){runOnUiThread(()->Toast.makeText(this,e.getMessage(),Toast.LENGTH_LONG).show());}});}catch(Exception e){Toast.makeText(this,e.getMessage(),Toast.LENGTH_LONG).show();}return;}if(request!=7)return;
    ArrayList<Uri> uris=new ArrayList<>();if(data.getClipData()!=null){for(int i=0;i<data.getClipData().getItemCount();i++)uris.add(data.getClipData().getItemAt(i).getUri());}else if(data.getData()!=null)uris.add(data.getData());
    engine.workers.execute(()->{try{for(Uri uri:uris){if(engine.selected.size()>=1000)break;try{getContentResolver().takePersistableUriPermission(uri,Intent.FLAG_GRANT_READ_URI_PERMISSION);}catch(SecurityException ignored){}String name="file";long size=-1;
      try(Cursor c=getContentResolver().query(uri,new String[]{OpenableColumns.DISPLAY_NAME,OpenableColumns.SIZE},null,null,null)){if(c!=null&&c.moveToFirst()){name=c.getString(0);if(!c.isNull(1))size=c.getLong(1);}}
      if(size<0)throw new IOException("Không xác định được kích thước file. Hãy tải file về máy trước.");
      Source f=new Source();f.id=random();f.name=name;f.size=size;f.uri=uri;engine.selected.add(f);
    }}catch(Exception e){runOnUiThread(()->Toast.makeText(this,e.getMessage(),Toast.LENGTH_LONG).show());}});
  }
  @Override protected void onNewIntent(Intent intent){super.onNewIntent(intent);setIntent(intent);receiveShare(intent);}
  void receiveShare(Intent intent){if(intent==null||engine==null)return;String action=intent.getAction();if(!Intent.ACTION_SEND.equals(action)&&!Intent.ACTION_SEND_MULTIPLE.equals(action))return;ArrayList<Uri> list=new ArrayList<>();if(Intent.ACTION_SEND_MULTIPLE.equals(action)){ArrayList<Uri> streams=intent.getParcelableArrayListExtra(Intent.EXTRA_STREAM);if(streams!=null)list.addAll(streams);}else{Uri stream=intent.getParcelableExtra(Intent.EXTRA_STREAM);if(stream!=null)list.add(stream);}CharSequence text=intent.getCharSequenceExtra(Intent.EXTRA_TEXT);engine.workers.execute(()->{try{for(Uri uri:list){if(!"content".equals(uri.getScheme()))continue;Source f=new Source();f.id=random();f.uri=uri;try(Cursor c=getContentResolver().query(uri,new String[]{OpenableColumns.DISPLAY_NAME,OpenableColumns.SIZE},null,null,null)){if(c==null||!c.moveToFirst()||c.isNull(1))throw new IOException("Hãy tải file về máy trước khi chia sẻ");f.name=c.getString(0);f.size=c.getLong(1);}engine.selected.add(f);}if(text!=null)engine.addText(text.toString());}catch(Exception e){runOnUiThread(()->Toast.makeText(this,e.getMessage(),Toast.LENGTH_LONG).show());}});}
  @Override public void onBackPressed(){if(web!=null){web.evaluateJavascript("document.getElementById('inputDialog').open ? document.getElementById('inputDialog').close() : document.querySelector('[data-tab=send]').click()",null);}else super.onBackPressed();}
  @Override protected void onDestroy(){if(multicast!=null&&multicast.isHeld())multicast.release();if(web!=null){web.removeJavascriptInterface("Native");web.destroy();}super.onDestroy();}
  static String random(){byte[] b=new byte[24];new SecureRandom().nextBytes(b);return hex(b);}
  static String hex(byte[] b){StringBuilder s=new StringBuilder();for(byte v:b)s.append(String.format(Locale.ROOT,"%02x",v&255));return s.toString();}
  static JSONObject obj(Object... pairs){JSONObject o=new JSONObject();try{for(int i=0;i<pairs.length;i+=2)o.put((String)pairs[i],pairs[i+1]);}catch(Exception e){throw new RuntimeException(e);}return o;}
  static boolean local(String ip){return ip!=null&&(ip.startsWith("10.")||ip.startsWith("192.168.")||ip.startsWith("127.")||ip.startsWith("169.254.")||ip.matches("172\\.(1[6-9]|2[0-9]|3[01])\\..*"));}
  static String clean(String name){String[] bits=name.replace('\\','/').split("/");String s=bits.length==0?"file":bits[bits.length-1];s=s.replaceAll("[<>:\"/\\\\|?*\\x00-\\x1f]","_").replaceAll("[. ]+$","");if(s.length()>180)s=s.substring(0,180);return s.isEmpty()?"file":s;}
  static class Source {String id,name;long size;Uri uri;JSONObject json(){return obj("id",id,"name",name,"size",size);}}
  static class Peer {String id,name,host,platform,publicKey;int port;long seen;JSONObject json(){return obj("id",id,"name",name,"host",host,"platform",platform,"port",port,"seen",seen);}}
  static class Transfer {
    String id,deviceName,direction,secret,remote,deviceId,verifiedKey;volatile String status="waiting",message="";volatile long transferred;volatile long touched=System.currentTimeMillis();long total,createdAt=System.currentTimeMillis();
    ArrayList<Uri> outputs=new ArrayList<>();ArrayList<Source> files=new ArrayList<>();HashMap<String,String> hashes=new HashMap<>();volatile boolean busy;File folder;Peer peer;volatile HttpURLConnection connection;volatile Socket socket;
    JSONObject json(){JSONArray list=new JSONArray();for(Source f:files)list.put(f.json());return obj("id",id,"deviceName",deviceName,"canFavorite",verifiedKey!=null,"direction",direction,"files",list,"total",total,"transferred",transferred,"status",status,"message",message,"createdAt",createdAt);}
  }
  static class Engine {
    final Context activity;final ContentResolver resolver;final String id,key=random();String name,notice="";volatile boolean running=true;int port=45878,uiPort;ServerSocket uiServer;SSLContext tlsContext;
    final CopyOnWriteArrayList<Source> selected=new CopyOnWriteArrayList<>();final ConcurrentHashMap<String,Peer> peers=new ConcurrentHashMap<>();
    final ConcurrentHashMap<String,Transfer> transfers=new ConcurrentHashMap<>();final ThreadPoolExecutor workers=new ThreadPoolExecutor(12,12,0,TimeUnit.MILLISECONDS,new ArrayBlockingQueue<Runnable>(24));final ScheduledExecutorService timer=Executors.newSingleThreadScheduledExecutor();
    ServerSocket server;MulticastSocket udp;android.content.SharedPreferences prefs;File root;PowerManager.WakeLock wake;String publicKey;PrivateKey privateKey;JSONObject favorites,recipients,replays;ConcurrentHashMap<String,long[]> rates=new ConcurrentHashMap<>();
    Engine(Context a){activity=a;resolver=a.getContentResolver();root=new File(a.getFilesDir(),"incoming");root.mkdirs();for(File f:root.listFiles())delete(f);
      prefs=a.getSharedPreferences("neardrop",MODE_PRIVATE);port=prefs.getInt("listenPort",45878);id=prefs.getString("id",random());name=prefs.getString("name",Build.MODEL);prefs.edit().putString("id",id).apply();
      try{favorites=new JSONObject(prefs.getString("favorites","{}"));recipients=new JSONObject(prefs.getString("recipients","{}"));replays=new JSONObject(prefs.getString("replays","{}"));KeyStore store=KeyStore.getInstance("AndroidKeyStore");store.load(null);
        if(!store.containsAlias("NearDropTLS")&&prefs.contains("privateKey")){
          KeyFactory factory=KeyFactory.getInstance("RSA");PrivateKey old=factory.generatePrivate(new PKCS8EncodedKeySpec(Base64.decode(prefs.getString("privateKey",""),Base64.DEFAULT)));PublicKey oldPublic=factory.generatePublic(new X509EncodedKeySpec(Base64.decode(prefs.getString("publicKey",""),Base64.DEFAULT)));
          X509Certificate cert=identityCertificate(old,oldPublic);
          store.setEntry("NearDropTLS",new KeyStore.PrivateKeyEntry(old,new java.security.cert.Certificate[]{cert}),new KeyProtection.Builder(KeyProperties.PURPOSE_SIGN|KeyProperties.PURPOSE_DECRYPT).setDigests(KeyProperties.DIGEST_SHA256,KeyProperties.DIGEST_SHA512).setSignaturePaddings(KeyProperties.SIGNATURE_PADDING_RSA_PKCS1,KeyProperties.SIGNATURE_PADDING_RSA_PSS).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_RSA_PKCS1,KeyProperties.ENCRYPTION_PADDING_RSA_OAEP).build());
        }
        if(!store.containsAlias("NearDropTLS")){KeyPairGenerator gen=KeyPairGenerator.getInstance("RSA","AndroidKeyStore");gen.initialize(new KeyGenParameterSpec.Builder("NearDropTLS",KeyProperties.PURPOSE_SIGN|KeyProperties.PURPOSE_DECRYPT).setKeySize(2048).setDigests(KeyProperties.DIGEST_SHA256,KeyProperties.DIGEST_SHA512).setSignaturePaddings(KeyProperties.SIGNATURE_PADDING_RSA_PKCS1,KeyProperties.SIGNATURE_PADDING_RSA_PSS).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_RSA_PKCS1,KeyProperties.ENCRYPTION_PADDING_RSA_OAEP).setCertificateSubject(new X500Principal("CN=NearDrop")).setCertificateSerialNumber(BigInteger.ONE).setCertificateNotBefore(new Date(System.currentTimeMillis()-86400000)).setCertificateNotAfter(new Date(System.currentTimeMillis()+10L*365*86400000)).build());gen.generateKeyPair();}
        privateKey=(PrivateKey)store.getKey("NearDropTLS",null);publicKey=Base64.encodeToString(store.getCertificate("NearDropTLS").getPublicKey().getEncoded(),Base64.NO_WRAP);prefs.edit().remove("privateKey").putString("publicKey",publicKey).apply();
        // Bind TLS to this app's identity explicitly. AndroidKeyStore is a
        // provider-backed store; do not depend on the default key manager's
        // alias enumeration or conversion of its non-exportable private key.
        // Preserve legacy identity keys and their pairing codes. Their original
        // Keystore authorizations cannot be expanded in place for Conscrypt's
        // prehashed/raw RSA callbacks. Use a separate transport key, certified
        // by the unchanged identity key, rather than deleting the identity.
        if(!store.containsAlias("NearDropTransport")){
          KeyPairGenerator transport=KeyPairGenerator.getInstance("RSA","AndroidKeyStore");
          transport.initialize(new KeyGenParameterSpec.Builder("NearDropTransport",KeyProperties.PURPOSE_SIGN|KeyProperties.PURPOSE_DECRYPT).setKeySize(2048)
            .setDigests(KeyProperties.DIGEST_NONE,KeyProperties.DIGEST_SHA256,KeyProperties.DIGEST_SHA384,KeyProperties.DIGEST_SHA512)
            .setSignaturePaddings(KeyProperties.SIGNATURE_PADDING_RSA_PKCS1,KeyProperties.SIGNATURE_PADDING_RSA_PSS)
            .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE,KeyProperties.ENCRYPTION_PADDING_RSA_PKCS1)
            .setCertificateSubject(new X500Principal("CN=NearDrop transport")).setCertificateSerialNumber(BigInteger.ONE)
            .setCertificateNotBefore(new Date(System.currentTimeMillis()-86400000)).setCertificateNotAfter(new Date(System.currentTimeMillis()+10L*365*86400000)).build());
          transport.generateKeyPair();
        }
        final PrivateKey tlsKey=(PrivateKey)store.getKey("NearDropTransport",null);
        final X509Certificate[] tlsChain=new X509Certificate[]{identityCertificate(privateKey,store.getCertificate("NearDropTransport").getPublicKey(),store.getCertificate("NearDropTLS").getPublicKey())};
        X509ExtendedKeyManager manager=new X509ExtendedKeyManager(){
          boolean rsa(String type){return "RSA".equals(type)||"RSASSA-PSS".equals(type);}
          public String[] getClientAliases(String type,java.security.Principal[] issuers){return null;}
          public String chooseClientAlias(String[] types,java.security.Principal[] issuers,Socket socket){return null;}
          public String[] getServerAliases(String type,java.security.Principal[] issuers){return rsa(type)?new String[]{"NearDropTLS"}:null;}
          public String chooseServerAlias(String type,java.security.Principal[] issuers,Socket socket){return rsa(type)?"NearDropTLS":null;}
          public String chooseEngineServerAlias(String type,java.security.Principal[] issuers,SSLEngine engine){return rsa(type)?"NearDropTLS":null;}
          public X509Certificate[] getCertificateChain(String alias){return "NearDropTLS".equals(alias)?tlsChain.clone():null;}
          public PrivateKey getPrivateKey(String alias){return "NearDropTLS".equals(alias)?tlsKey:null;}
        };
        tlsContext=SSLContext.getInstance("TLS");tlsContext.init(new KeyManager[]{manager},null,new SecureRandom());
      }catch(Exception e){throw new RuntimeException("Không khởi tạo được khóa thiết bị",e);}
      wake=((PowerManager)a.getSystemService(POWER_SERVICE)).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK,"NearDrop:transfer");wake.setReferenceCounted(false);
    }
    JSONObject info(){return obj("app","neardrop","version",1,"id",id,"name",name,"platform","android","port",port,"protocol","https","publicKey",publicKey);}
    static byte[] der(int tag,byte[]... parts)throws Exception{ByteArrayOutputStream value=new ByteArrayOutputStream();for(byte[] part:parts)value.write(part);byte[] bytes=value.toByteArray();ByteArrayOutputStream out=new ByteArrayOutputStream();out.write(tag);if(bytes.length<128)out.write(bytes.length);else{int count=0;for(int n=bytes.length;n>0;n>>>=8)count++;out.write(128|count);for(int n=count-1;n>=0;n--)out.write(bytes.length>>>(n*8));}out.write(bytes);return out.toByteArray();}
    static X509Certificate identityCertificate(PrivateKey key,PublicKey pub)throws Exception{
      return identityCertificate(key,pub,pub);
    }
    static X509Certificate identityCertificate(PrivateKey key,PublicKey pub,PublicKey issuer)throws Exception{
      byte[] algorithm=der(48,der(6,new byte[]{42,(byte)134,72,(byte)134,(byte)247,13,1,1,11}),der(5,new byte[0]));
      byte[] name=new X500Principal("CN=NearDrop").getEncoded();java.text.SimpleDateFormat format=new java.text.SimpleDateFormat("yyyyMMddHHmmss'Z'",Locale.ROOT);format.setTimeZone(TimeZone.getTimeZone("UTC"));
      byte[] validity=der(48,der(24,format.format(new Date(System.currentTimeMillis()-86400000)).getBytes(StandardCharsets.US_ASCII)),der(24,format.format(new Date(System.currentTimeMillis()+10L*365*86400000)).getBytes(StandardCharsets.US_ASCII)));
      byte[] tbs=der(48,der(2,new byte[]{1}),algorithm,name,validity,name,pub.getEncoded());Signature signer=Signature.getInstance("SHA256withRSA");signer.initSign(key);signer.update(tbs);byte[] encoded=der(48,tbs,algorithm,der(3,new byte[]{0},signer.sign()));
      X509Certificate certificate=(X509Certificate)java.security.cert.CertificateFactory.getInstance("X.509").generateCertificate(new ByteArrayInputStream(encoded));certificate.verify(issuer);return certificate;
    }
    static String pairingCode(String key)throws Exception{return hex(MessageDigest.getInstance("SHA-256").digest(Base64.decode(key,Base64.DEFAULT))).substring(0,12).toUpperCase(Locale.ROOT);}
    static byte[] offerMessage(JSONObject b)throws Exception{StringBuilder s=new StringBuilder(b.getJSONObject("device").getString("id")).append('\n').append(b.getJSONObject("device").getString("name")).append('\n').append(b.getString("recipientKey")).append('\n').append(b.getLong("timestamp")).append('\n').append(b.getString("id")).append('\n').append(b.getString("secret"));JSONArray files=b.getJSONArray("files");for(int i=0;i<files.length();i++){JSONObject f=files.getJSONObject(i);s.append('\n').append(f.getString("id")).append(':').append(f.getLong("size")).append(':').append(Base64.encodeToString(f.getString("name").getBytes(StandardCharsets.UTF_8),Base64.NO_WRAP));}return s.toString().getBytes(StandardCharsets.UTF_8);}
    ArrayList<String> addresses(){ArrayList<String> a=new ArrayList<>();try{Enumeration<NetworkInterface> nets=NetworkInterface.getNetworkInterfaces();while(nets.hasMoreElements()){NetworkInterface n=nets.nextElement();if(!n.isUp()||n.isLoopback())continue;Enumeration<InetAddress> ips=n.getInetAddresses();while(ips.hasMoreElements()){InetAddress ip=ips.nextElement();if(ip instanceof Inet4Address&&local(ip.getHostAddress()))a.add(ip.getHostAddress());}}}catch(Exception ignored){}return a;}
    JSONObject state(){JSONArray ps=new JSONArray(),ts=new JSONArray(),fs=new JSONArray();long now=System.currentTimeMillis();for(Peer p:peers.values())if(now-p.seen<18000)try{JSONObject item=p.json();JSONObject favorite=favorites.optJSONObject(p.id),recipient=recipients.optJSONObject(p.id);item.put("trusted",(favorite!=null&&favorite.optBoolean("paired")&&p.publicKey.equals(favorite.optString("publicKey")))||(recipient!=null&&p.publicKey.equals(recipient.optString("publicKey"))));ps.put(item);}catch(Exception ignored){}
      ArrayList<Transfer> ordered=new ArrayList<>(transfers.values());Collections.sort(ordered,(a,b)->Long.compare(b.createdAt,a.createdAt));for(int i=0;i<Math.min(60,ordered.size());i++)ts.put(ordered.get(i).json());for(Source f:selected)fs.put(f.json());
      JSONArray favs=new JSONArray();synchronized(favorites){Iterator<String> keys=favorites.keys();while(keys.hasNext()){String k=keys.next();favs.put(obj("id",k,"name",favorites.optJSONObject(k).optString("name")));}}
      JSONObject self=info();try{self.put("display",new JSONObject(prefs.getString("display","{}")));self.put("pairingCode",pairingCode(publicKey));self.put("addresses",new JSONArray(addresses()));self.put("downloadDir",prefs.getString("destination","Download/NearDrop"));}catch(Exception ignored){}return obj("favorites",favs,"self",self,"peers",ps,"transfers",ts,"selected",fs,"notice",notice);
    }
    void start()throws Exception {loadHistory();
      for(int i=0;;i++){try{server=tlsContext.getServerSocketFactory().createServerSocket();((SSLServerSocket)server).setEnabledProtocols(new String[]{"TLSv1.2","TLSv1.3"});server.setReuseAddress(true);server.bind(new InetSocketAddress("0.0.0.0",port));break;}catch(BindException e){if(i>=20)throw e;port++;}}
      uiServer=new ServerSocket(0,20,InetAddress.getByName("127.0.0.1"));uiPort=uiServer.getLocalPort();new Thread(()->{while(running){try{Socket s=uiServer.accept();s.setSoTimeout(15000);try{workers.execute(()->handle(s));}catch(RejectedExecutionException full){s.close();}}catch(Exception e){if(!running)break;}}},"NearDrop local UI").start();
      new Thread(()->{while(running){try{Socket s=server.accept();s.setSoTimeout(30000);workers.execute(()->handle(s));}catch(Exception e){if(!running)break;}}},"NearDrop HTTP").start();
      try{udp=new MulticastSocket(null);udp.setReuseAddress(true);udp.bind(new InetSocketAddress(45877));udp.setTimeToLive(1);udp.setBroadcast(true);
        for(String ip:addresses())try{udp.joinGroup(new InetSocketAddress("239.255.77.77",45877),NetworkInterface.getByInetAddress(InetAddress.getByName(ip)));}catch(Exception ignored){}
        new Thread(()->{byte[] buffer=new byte[8192];while(running){try{DatagramPacket packet=new DatagramPacket(buffer,buffer.length);udp.receive(packet);String host=packet.getAddress().getHostAddress();if(!local(host))continue;
          JSONObject p=new JSONObject(new String(packet.getData(),0,packet.getLength(),StandardCharsets.UTF_8));if(!p.optString("app").equals("neardrop")||p.optInt("version")!=1||p.optString("id").equals(id))continue;
          Peer peer=peer(p,host);boolean fresh=!peers.containsKey(peer.id);peers.put(peer.id,peer);if(peers.size()>256)peers.remove(peers.keys().nextElement());if(fresh)announce();
        }catch(Exception e){if(!running)break;}}},"NearDrop discovery").start();
      }catch(Exception e){notice="Tìm tự động chưa hoạt động. Hãy kết nối bằng địa chỉ IP.";}
      timer.scheduleAtFixedRate(()->{announce();try{if(workers.getActiveCount()<8)workers.execute(()->refreshFavoriteNames());}catch(Exception ignored){}boolean active=false;long now=System.currentTimeMillis();for(Transfer t:transfers.values()){if(t.direction.equals("in")&&t.status.equals("receiving")&&now-t.touched>120000)cancel(t,"Phiên nhận không hoạt động đã hết hạn");if(transfers.size()>100&&!Arrays.asList("waiting","receiving","sending","verifying").contains(t.status))transfers.remove(t.id);if(t.direction.equals("in")&&t.status.equals("waiting")&&now-t.createdAt>90000){t.status="expired";t.message="Yêu cầu đã hết hạn";}if(t.status.equals("sending")||t.status.equals("receiving")||t.status.equals("verifying"))active=true;}
        if(active&&!wake.isHeld())wake.acquire(10*60*1000L);else if(!active&&wake.isHeld())wake.release();
      },0,4,TimeUnit.SECONDS);
    }
    Peer peer(JSONObject o,String host)throws Exception {Peer p=new Peer();p.id=o.getString("id");p.publicKey=o.optString("publicKey");p.name=o.optString("name","Thiết bị");if(p.name.length()>80)p.name=p.name.substring(0,80);p.platform=o.optString("platform").equals("android")?"android":"windows";p.port=o.getInt("port");if(p.port<1||p.port>65535||p.id.length()>80||p.id.isEmpty())throw new IOException("Thiết bị không hợp lệ");p.host=host;p.seen=System.currentTimeMillis();return p;}
    void refreshFavoriteNames(){for(Peer p:peers.values()){JSONObject favorite;synchronized(favorites){favorite=favorites.optJSONObject(p.id);}if(favorite==null||p.name.equals(favorite.optString("name")))continue;try{JSONObject info=request(p.host,p.port,"GET","/v1/info",null,favorite.optString("publicKey"));synchronized(favorites){if(info.optString("id").equals(p.id)&&info.optString("publicKey").equals(favorite.optString("publicKey"))){favorite.put("name",info.optString("name"));prefs.edit().putString("favorites",favorites.toString()).apply();}}}catch(Exception ignored){}}}
    void announce(){if(udp==null||udp.isClosed())return;byte[] data=info().toString().getBytes(StandardCharsets.UTF_8);for(String host:new String[]{"239.255.77.77","255.255.255.255"})try{udp.send(new DatagramPacket(data,data.length,InetAddress.getByName(host),45877));}catch(Exception ignored){}}
    static String line(InputStream in)throws IOException{ByteArrayOutputStream out=new ByteArrayOutputStream();for(int c;(c=in.read())!=-1;){if(c=='\n')break;if(c!='\r')out.write(c);if(out.size()>8192)throw new IOException("Header quá lớn");}return out.toString("UTF-8");}
    static JSONObject body(InputStream in,long length)throws Exception{if(length<0||length>1048576)throw new IOException("Yêu cầu quá lớn");byte[] data=new byte[(int)length];int offset=0;while(offset<data.length){int n=in.read(data,offset,data.length-offset);if(n<0)throw new EOFException();offset+=n;}return new JSONObject(data.length==0?"{}":new String(data,StandardCharsets.UTF_8));}
    static void reply(OutputStream out,int status,JSONObject data)throws IOException{byte[] bytes=data.toString().getBytes(StandardCharsets.UTF_8);replyBytes(out,status,"application/json; charset=utf-8",bytes);}
    static void replyBytes(OutputStream out,int status,String type,byte[] bytes)throws IOException{out.write(("HTTP/1.1 "+status+" "+(status==200?"OK":"Error")+"\r\nContent-Type: "+type+"\r\nContent-Length: "+bytes.length+"\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n").getBytes(StandardCharsets.UTF_8));out.write(bytes);out.flush();}
    void handle(Socket socket){try(Socket s=socket){
      if(s instanceof SSLSocket){try{((SSLSocket)s).startHandshake();}catch(IOException e){android.util.Log.e("NearDrop","Incoming TLS handshake failed",e);Throwable cause=e;while(cause.getCause()!=null&&cause.getCause()!=cause)cause=cause.getCause();notice="Không thiết lập được TLS nhận: "+cause.getClass().getSimpleName()+": "+cause.getMessage();return;}}
      BufferedInputStream in=new BufferedInputStream(s.getInputStream());OutputStream out=s.getOutputStream();try{
      String[] request=line(in).split(" ");if(request.length<2)throw new IOException("HTTP không hợp lệ");String method=request[0],route=request[1].split("\\?")[0];Map<String,String> headers=new HashMap<>();int headerSize=0;
      for(String l;!(l=line(in)).isEmpty();){headerSize+=l.length();if(headerSize>32768)throw new IOException("Header quá lớn");int colon=l.indexOf(':');if(colon>0)headers.put(l.substring(0,colon).toLowerCase(Locale.ROOT),l.substring(colon+1).trim());}
      long length=Long.parseLong(headers.getOrDefault("content-length","0"));String remote=s.getInetAddress().getHostAddress();String origin=headers.get("origin");if(origin!=null&&!origin.equals("http://127.0.0.1:"+uiPort)){reply(out,403,obj("error","Origin không hợp lệ"));return;}
      if(route.startsWith("/api/")){
        if(!s.getInetAddress().isLoopbackAddress()||!key.equals(headers.get("x-neardrop-key"))){reply(out,403,obj("error","Không có quyền"));return;}
        if(route.equals("/api/diagnose")&&method.equals("POST")){JSONArray checks=new JSONArray();for(Peer p:peers.values()){try{request(p.host,p.port,"GET","/v1/info",null);checks.put(obj("name",p.name,"address",p.host+":"+p.port,"ok",true));}catch(Exception e){checks.put(obj("name",p.name,"address",p.host+":"+p.port,"ok",false,"error",e.getMessage()));}}reply(out,200,obj("checks",checks,"explanation","Kiểm tra chiều gửi đi. Nếu gửi được nhưng không nhận được hãy kiểm tra tường lửa bên nhận."));return;}if(route.equals("/api/state")&&method.equals("GET")){reply(out,200,state());return;}
        if(!method.equals("POST")){reply(out,405,obj("error","Method"));return;}
        JSONObject b=body(in,length);control(route,b);reply(out,200,obj("ok",true));return;
      }
      if(route.startsWith("/v1/")&&!(s instanceof SSLSocket)){reply(out,403,obj("error","Yêu cầu HTTPS"));return;}
      if(!local(remote)){reply(out,403,obj("error","Chỉ dùng trong mạng nội bộ"));return;}
      if(route.equals("/v1/info")&&method.equals("GET")){reply(out,200,info());return;}
      if(route.equals("/v1/offer")&&method.equals("POST")){
        long[] rate=rates.computeIfAbsent(remote,k->new long[]{System.currentTimeMillis(),0});synchronized(rate){if(System.currentTimeMillis()-rate[0]>60000){rate[0]=System.currentTimeMillis();rate[1]=0;}if(++rate[1]>12){reply(out,429,obj("error","Quá nhiều yêu cầu. Thử lại sau một phút"));return;}}if(rates.size()>256)rates.remove(rates.keys().nextElement());JSONObject b=body(in,length);String tid=b.getString("id"),secret=b.getString("secret");if(!tid.matches("[a-f0-9]{48}")||!secret.matches("[a-f0-9]{48}")||transfers.containsKey(tid))throw new IOException("Phiên không hợp lệ");
        synchronized(replays){if(!publicKey.equals(b.optString("recipientKey"))||Math.abs(System.currentTimeMillis()-b.optLong("timestamp"))>120000||replays.has(tid))throw new IOException("Yêu cầu hết hạn hoặc sai thiết bị nhận");}int count=0;for(Transfer t:transfers.values())if(t.direction.equals("in")&&(t.status.equals("waiting")||t.status.equals("receiving")||t.status.equals("verifying")))count++;if(count>=3){reply(out,429,obj("error","Thiết bị đang bận"));return;}
        Transfer t=new Transfer();t.id=tid;t.secret=secret;t.direction="in";t.remote=remote;t.deviceName=b.getJSONObject("device").getString("name");if(t.deviceName.length()>80)t.deviceName=t.deviceName.substring(0,80);
        JSONArray files=b.getJSONArray("files");if(files.length()<1||files.length()>1000)throw new IOException("Danh sách file không hợp lệ");HashSet<String> ids=new HashSet<>();
        for(int i=0;i<files.length();i++){JSONObject f=files.getJSONObject(i);Source src=new Source();src.id=f.getString("id");src.name=f.getString("name");src.size=f.getLong("size");if(!src.id.matches("[a-zA-Z0-9_-]{1,80}")||!ids.add(src.id)||src.name.isEmpty()||src.size<0||src.size>9007199254740991L-t.total)throw new IOException("File không hợp lệ");t.files.add(src);t.total+=src.size;}
        t.deviceId=b.getJSONObject("device").optString("id");if(!t.deviceId.matches("[a-f0-9]{48}")||b.getJSONObject("device").optString("publicKey").length()>4096)throw new IOException("Nhận dạng không hợp lệ");try{String pub=b.getJSONObject("device").getString("publicKey");Signature verifier=Signature.getInstance("SHA256withRSA");verifier.initVerify(KeyFactory.getInstance("RSA").generatePublic(new X509EncodedKeySpec(Base64.decode(pub,Base64.DEFAULT))));verifier.update(offerMessage(b));if(verifier.verify(Base64.decode(b.getString("signature"),Base64.DEFAULT)))t.verifiedKey=pub;}catch(Exception ignored){}
        if(t.verifiedKey==null)throw new IOException("Chữ ký người gửi không hợp lệ");synchronized(replays){long now=System.currentTimeMillis();ArrayList<String> expired=new ArrayList<>();Iterator<String> it=replays.keys();while(it.hasNext()){String k=it.next();if(now-replays.optLong(k)>180000)expired.add(k);}for(String k:expired)replays.remove(k);replays.put(t.id,now);prefs.edit().putString("replays",replays.toString()).commit();}transfers.put(t.id,t);synchronized(favorites){JSONObject favorite=favorites.optJSONObject(t.deviceId);if(favorite!=null&&t.verifiedKey.equals(favorite.optString("publicKey"))){if(!t.deviceName.equals(favorite.optString("name"))){favorite.put("name",t.deviceName);prefs.edit().putString("favorites",favorites.toString()).apply();}if(t.total<=1073741824L&&favorite.optBoolean("paired"))accept(t);}}
        reply(out,200,obj("status",t.status));return;
      }
      if(route.equals("/v1/status")&&method.equals("POST")){Transfer t=auth(body(in,length),remote);reply(out,200,obj("status",t.status,"message",t.message));return;}
      if(route.equals("/v1/cancel")&&method.equals("POST")){Transfer t=auth(body(in,length),remote);cancel(t,"Người gửi đã hủy");reply(out,200,obj("ok",true));return;}
      if(route.equals("/v1/upload")&&method.equals("POST")){Transfer t=auth(obj("id",headers.get("x-transfer-id"),"secret",headers.get("x-transfer-secret")),remote);receive(t,headers.get("x-file-id"),length,in,s);reply(out,200,obj("ok",true));return;}
      if(route.equals("/v1/finish")&&method.equals("POST")){JSONObject b=body(in,length);Transfer t=auth(b,remote);finish(t,b.getJSONObject("hashes"));reply(out,200,obj("ok",true));return;}
      if(method.equals("GET")&&(route.equals("/")||route.equals("/index.html")||route.equals("/app.js")||route.equals("/style.css")||route.equals("/extras.js"))){String asset=route.equals("/")?"index.html":route.substring(1);try(InputStream a=activity.getAssets().open(asset)){ByteArrayOutputStream buffer=new ByteArrayOutputStream();byte[] chunk=new byte[8192];int n;while((n=a.read(chunk))!=-1)buffer.write(chunk,0,n);replyBytes(out,200,asset.endsWith(".js")?"text/javascript; charset=utf-8":asset.endsWith(".css")?"text/css; charset=utf-8":"text/html; charset=utf-8",buffer.toByteArray());}return;}
      reply(out,404,obj("error","Không tìm thấy"));
    }catch(Exception e){try{reply(out,400,obj("error",e.getMessage()==null?"Lỗi truyền file":e.getMessage()));}catch(Exception ignored){}}}catch(Exception ignored){}}
    void control(String route,JSONObject b)throws Exception {
      if(route.equals("/api/text")){addText(b.getString("text"));return;}
      if(route.equals("/api/diagnose"))return;
      if(route.equals("/api/unfavorite")){synchronized(favorites){favorites.remove(b.getString("id"));prefs.edit().putString("favorites",favorites.toString()).apply();}return;}
      if(route.equals("/api/clear")){selected.clear();return;}
      if(route.equals("/api/remove")){String id=b.getString("id");for(Source f:selected)if(f.id.equals(id))selected.remove(f);return;}
      if(route.equals("/api/settings")){if(b.has("display"))prefs.edit().putString("display",b.getJSONObject("display").toString()).apply();if(b.has("port")){int value=b.getInt("port");if(value<1024||value>65535)throw new IOException("Cổng phải từ 1024 đến 65535");prefs.edit().putInt("listenPort",value).apply();}String n=b.optString("name").trim();if(!n.isEmpty()){name=n.substring(0,Math.min(60,n.length()));prefs.edit().putString("name",name).apply();announce();}return;}
      if(route.equals("/api/connect")){String address=b.getString("address").trim();if(!address.matches("\\d{1,3}(\\.\\d{1,3}){3}(:\\d{1,5})?"))throw new IOException("Nhập IP nội bộ, ví dụ 192.168.1.5:45878");String[] parts=address.split(":");if(!local(parts[0]))throw new IOException("Hãy nhập IP mạng nội bộ");int p=parts.length>1?Integer.parseInt(parts[1]):45878;if(p<1||p>65535)throw new IOException("Cổng không hợp lệ");JSONObject o=request(parts[0],p,"GET","/v1/info",null);if(!o.optString("app").equals("neardrop")||o.optInt("version")!=1||o.optString("id").equals(id))throw new IOException("Địa chỉ không phải thiết bị NearDrop khác");Peer peer=peer(o,parts[0]);peer.port=p;peer.seen+=86400000;peers.put(peer.id,peer);return;}
      if(route.equals("/api/send")){
        Peer p=peers.get(b.getString("peerId"));if(p==null)throw new IOException("Thiết bị không còn trong mạng");synchronized(favorites){JSONObject pinned=favorites.optJSONObject(p.id);if(pinned==null||!pinned.optBoolean("paired"))pinned=recipients.optJSONObject(p.id);if(pinned==null){if(p.publicKey==null||!b.optString("recipientCode").replaceAll("[ -]", "").toUpperCase(Locale.ROOT).equals(pairingCode(p.publicKey)))throw new IOException("Hãy nhập mã trong Cài đặt trên thiết bị nhận");recipients.put(p.id,obj("publicKey",p.publicKey));prefs.edit().putString("recipients",recipients.toString()).commit();}else if(!p.publicKey.equals(pinned.optString("publicKey")))throw new IOException("Khóa thiết bị nhận đã thay đổi");}if(selected.isEmpty())throw new IOException("Hãy chọn file trước");
        for(Transfer t:transfers.values())if(t.direction.equals("out")&&(t.status.equals("waiting")||t.status.equals("sending")||t.status.equals("verifying")))throw new IOException("Hãy chờ lượt gửi hiện tại hoàn tất");
        Transfer t=new Transfer();t.id=random();t.secret=random();t.direction="out";t.deviceName=p.name;t.peer=p;t.files.addAll(selected);for(Source f:t.files)t.total+=f.size;transfers.put(t.id,t);workers.execute(()->send(t));return;
      }
      if(route.equals("/api/history-file")){Transfer entry=transfers.get(b.optString("id"));if(entry!=null&&entry.direction.equals("in")&&entry.status.equals("completed")&&!entry.outputs.isEmpty()){Uri uri=entry.outputs.get(0);Intent open=new Intent(Intent.ACTION_VIEW).setDataAndType(uri,"*/*").addFlags(Intent.FLAG_ACTIVITY_NEW_TASK|Intent.FLAG_GRANT_READ_URI_PERMISSION);activity.startActivity(open);return;}throw new IOException("File không còn ở nơi đã lưu");}Transfer t=transfers.get(b.optString("id"));if(t==null)throw new IOException("Yêu cầu đã hết hạn");
      if(route.equals("/api/accept")){if(b.optBoolean("favorite")){if(t.verifiedKey==null)throw new IOException("Thiết bị cần cập nhật NearDrop để thêm yêu thích");if(!b.optString("pairingCode").replaceAll("[ -]","").toUpperCase(Locale.ROOT).equals(pairingCode(t.verifiedKey)))throw new IOException("Mã không khớp. Xem mã trong Cài đặt trên chính thiết bị gửi.");}accept(t);if(b.optBoolean("favorite")){synchronized(favorites){favorites.put(t.deviceId,obj("name",t.deviceName,"publicKey",t.verifiedKey,"paired",true));prefs.edit().putString("favorites",favorites.toString()).apply();}}return;}
      if(route.equals("/api/reject")){if(t.direction.equals("in")&&t.status.equals("waiting"))t.status="rejected";return;}
      if(route.equals("/api/cancel")){cancel(t,"Đã hủy");if(t.direction.equals("out"))workers.execute(()->{try{call(t,"/v1/cancel",null);}catch(Exception ignored){}});return;}
      throw new IOException("Lệnh không tồn tại");
    }
    Transfer auth(JSONObject b,String remote)throws Exception {Transfer t=transfers.get(b.getString("id"));if(t==null||!t.direction.equals("in")||!t.secret.equals(b.optString("secret"))||!t.remote.equals(remote))throw new IOException("Phiên gửi không hợp lệ");return t;}
    synchronized void accept(Transfer t)throws Exception{synchronized(t){if(!t.direction.equals("in")||!t.status.equals("waiting"))throw new IOException("Yêu cầu đã hết hạn");long reserved=0;for(Transfer other:transfers.values())if(other!=t&&other.direction.equals("in")&&(other.status.equals("receiving")||other.status.equals("verifying")))reserved+=other.total;if(root.getUsableSpace()<t.total*2+reserved*2+104857600)throw new IOException("Không đủ dung lượng trống");t.folder=new File(root,t.id);if(!t.folder.mkdir())throw new IOException("Không tạo được thư mục nhận");t.status="receiving";t.touched=System.currentTimeMillis();}}
    void receive(Transfer t,String fileId,long size,InputStream in,Socket socket)throws Exception {
      Source f=null;synchronized(t){if(!t.status.equals("receiving")||t.busy)throw new IOException("Chưa sẵn sàng nhận");for(Source src:t.files)if(src.id.equals(fileId))f=src;if(f==null||t.hashes.containsKey(fileId)||size!=f.size)throw new IOException("File hoặc kích thước không hợp lệ");t.busy=true;t.socket=socket;}
      try(FileOutputStream out=new FileOutputStream(new File(t.folder,fileId))){MessageDigest hash=MessageDigest.getInstance("SHA-256");byte[] buffer=new byte[128*1024];long remaining=size;while(remaining>0){if(t.status.equals("cancelled"))throw new IOException("Đã hủy");int n=in.read(buffer,0,(int)Math.min(buffer.length,remaining));if(n<0)throw new EOFException("File chưa nhận đủ");out.write(buffer,0,n);hash.update(buffer,0,n);remaining-=n;t.transferred+=n;t.touched=System.currentTimeMillis();}out.flush();out.getFD().sync();synchronized(t){t.hashes.put(fileId,hex(hash.digest()));}}
      catch(Exception e){fail(t,e);throw e;}finally{t.busy=false;t.socket=null;if(t.status.equals("cancelled"))delete(t.folder);}
    }
    void finish(Transfer t,JSONObject expected)throws Exception {
      synchronized(t){if(!t.status.equals("receiving")||t.busy||t.hashes.size()!=t.files.size())throw new IOException("Chưa nhận đủ file");for(Source f:t.files)if(!t.hashes.get(f.id).equals(expected.optString(f.id))){IOException e=new IOException("Kiểm tra SHA-256 không khớp");fail(t,e);throw e;}t.status="verifying";}
      ArrayList<Uri> outputs=new ArrayList<>();try{
        for(Source f:t.files){if(t.status.equals("cancelled"))throw new IOException("Đã hủy");ContentValues values=new ContentValues();values.put(MediaStore.Downloads.DISPLAY_NAME,clean(f.name));values.put(MediaStore.Downloads.MIME_TYPE,"application/octet-stream");values.put(MediaStore.Downloads.RELATIVE_PATH,Environment.DIRECTORY_DOWNLOADS+"/NearDrop");values.put(MediaStore.Downloads.IS_PENDING,1);
          String dest=prefs.getString("destination",null);Uri uri=dest==null?resolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI,values):DocumentsContract.createDocument(resolver,DocumentsContract.buildDocumentUriUsingTree(Uri.parse(dest),DocumentsContract.getTreeDocumentId(Uri.parse(dest))),"application/octet-stream",clean(f.name));if(uri==null)throw new IOException("Không lưu được file vào Download");outputs.add(uri);
          try(InputStream input=new FileInputStream(new File(t.folder,f.id));OutputStream output=resolver.openOutputStream(uri)){if(output==null)throw new IOException("Không mở được file nhận");byte[] buffer=new byte[128*1024];int n;while((n=input.read(buffer))!=-1){if(t.status.equals("cancelled"))throw new IOException("Đã hủy");output.write(buffer,0,n);}}
        }
        for(Uri uri:outputs){if(prefs.contains("destination"))continue;ContentValues values=new ContentValues();values.put(MediaStore.Downloads.IS_PENDING,0);resolver.update(uri,values,null,null);}t.outputs.addAll(outputs);t.status="completed";t.message="Đã lưu file nhận";saveHistory();delete(t.folder);
      }catch(Exception e){for(Uri uri:outputs)try{resolver.delete(uri,null,null);}catch(Exception ignored){}fail(t,e);throw e;}
    }
    HttpURLConnection secureConnection(String host,int port,String route)throws Exception{return secureConnection(host,port,route,null);}
    HttpURLConnection secureConnection(String host,int port,String route,String forced)throws Exception {
      String expected=null;for(Peer p:peers.values())if(p.host.equals(host)&&p.port==port){synchronized(favorites){JSONObject favorite=favorites.optJSONObject(p.id);JSONObject recipient=recipients.optJSONObject(p.id);expected=favorite!=null&&favorite.optBoolean("paired")?favorite.optString("publicKey"):recipient!=null?recipient.optString("publicKey"):p.publicKey;}break;}
      final String pinned=forced!=null?forced:expected;SSLContext ctx=SSLContext.getInstance("TLS");ctx.init(null,new TrustManager[]{new X509TrustManager(){public X509Certificate[] getAcceptedIssuers(){return new X509Certificate[0];}public void checkClientTrusted(X509Certificate[] c,String a)throws java.security.cert.CertificateException{throw new java.security.cert.CertificateException("Unsupported");}public void checkServerTrusted(X509Certificate[] chain,String auth)throws java.security.cert.CertificateException{if(chain==null||chain.length==0)throw new java.security.cert.CertificateException("Thiếu chứng chỉ");chain[0].checkValidity();String actual=Base64.encodeToString(chain[0].getPublicKey().getEncoded(),Base64.NO_WRAP);if(pinned!=null&&!pinned.isEmpty()&&!pinned.equals(actual)){try{chain[0].verify(KeyFactory.getInstance("RSA").generatePublic(new X509EncodedKeySpec(Base64.decode(pinned,Base64.DEFAULT))));}catch(Exception e){throw new java.security.cert.CertificateException("Khóa thiết bị đã thay đổi. Hãy ghép đôi lại.",e);}}}}},new SecureRandom());
      HttpsURLConnection c=(HttpsURLConnection)new URL("https",host,port,route).openConnection();c.setSSLSocketFactory(ctx.getSocketFactory());c.setHostnameVerifier((hostname,session)->hostname.equals(host));return c;
    }
    JSONObject request(String host,int port,String method,String route,JSONObject data)throws Exception{return request(host,port,method,route,data,null);}
    JSONObject request(String host,int port,String method,String route,JSONObject data,String pinned)throws Exception {
      HttpURLConnection c=secureConnection(host,port,route,pinned);c.setConnectTimeout(10000);c.setReadTimeout(15000);c.setRequestMethod(method);c.setInstanceFollowRedirects(false);
      try{if(data!=null){byte[] bytes=data.toString().getBytes(StandardCharsets.UTF_8);c.setDoOutput(true);c.setFixedLengthStreamingMode(bytes.length);c.setRequestProperty("Content-Type","application/json");try(OutputStream out=c.getOutputStream()){out.write(bytes);}}
        int status=c.getResponseCode();InputStream in=status>=400?c.getErrorStream():c.getInputStream();if(in==null)throw new IOException("Không có phản hồi");ByteArrayOutputStream buffer=new ByteArrayOutputStream();try(InputStream src=in){byte[] bytes=new byte[8192];int n;while((n=src.read(bytes))!=-1){buffer.write(bytes,0,n);if(buffer.size()>1048576)throw new IOException("Phản hồi quá lớn");}}
        JSONObject value=new JSONObject(buffer.toString("UTF-8"));if(status>=400)throw new IOException(value.optString("error","Thiết bị từ chối"));return value;
      }finally{c.disconnect();}
    }
    JSONObject call(Transfer t,String route,JSONObject extra)throws Exception {JSONObject b=obj("id",t.id,"secret",t.secret);if(extra!=null){Iterator<String> keys=extra.keys();while(keys.hasNext()){String k=keys.next();b.put(k,extra.get(k));}}return request(t.peer.host,t.peer.port,"POST",route,b,t.peer.publicKey);}
    void send(Transfer t){try{
      JSONArray files=new JSONArray();for(Source f:t.files)files.put(f.json());JSONObject offer=obj("id",t.id,"secret",t.secret,"device",info(),"recipientKey",t.peer.publicKey,"timestamp",System.currentTimeMillis(),"files",files);Signature signer=Signature.getInstance("SHA256withRSA");signer.initSign(privateKey);signer.update(offerMessage(offer));offer.put("signature",Base64.encodeToString(signer.sign(),Base64.NO_WRAP));call(t,"/v1/offer",offer);String status="waiting";long deadline=System.currentTimeMillis()+95000;
      while(status.equals("waiting")){if(t.status.equals("cancelled"))return;if(System.currentTimeMillis()>deadline)throw new IOException("Thiết bị chưa xác nhận nhận file");Thread.sleep(650);status=call(t,"/v1/status",null).getString("status");}
      if(t.status.equals("cancelled"))return;if(!status.equals("receiving")){t.status=status.equals("rejected")?"rejected":status.equals("cancelled")?"cancelled":"expired";t.message=status.equals("rejected")?"Người nhận đã từ chối":"Yêu cầu nhận đã kết thúc";return;}
      t.status="sending";JSONObject hashes=new JSONObject();for(Source f:t.files){if(t.status.equals("cancelled"))return;hashes.put(f.id,upload(t,f));}if(t.status.equals("cancelled"))return;t.status="verifying";call(t,"/v1/finish",obj("hashes",hashes));t.status="completed";t.message="Thiết bị đã nhận và kiểm tra đủ file";saveHistory();
    }catch(Exception e){fail(t,e);try{call(t,"/v1/cancel",null);}catch(Exception ignored){}}}
    String upload(Transfer t,Source f)throws Exception {
      HttpURLConnection c=secureConnection(t.peer.host,t.peer.port,"/v1/upload",t.peer.publicKey);t.connection=c;c.setConnectTimeout(10000);c.setReadTimeout(30000);c.setInstanceFollowRedirects(false);c.setRequestMethod("POST");c.setDoOutput(true);c.setFixedLengthStreamingMode(f.size);c.setRequestProperty("X-Transfer-Id",t.id);c.setRequestProperty("X-Transfer-Secret",t.secret);c.setRequestProperty("X-File-Id",f.id);
      MessageDigest hash=MessageDigest.getInstance("SHA-256");long count=0;try{
        try(InputStream input=resolver.openInputStream(f.uri);OutputStream out=c.getOutputStream()){if(input==null)throw new IOException("Không đọc được file nguồn");byte[] buffer=new byte[128*1024];int n;while((n=input.read(buffer))!=-1){if(t.status.equals("cancelled"))throw new IOException("Đã hủy");count+=n;if(count>f.size)throw new IOException("File nguồn đã thay đổi");out.write(buffer,0,n);hash.update(buffer,0,n);t.transferred+=n;}}
        if(count!=f.size)throw new IOException("File nguồn đã thay đổi");if(c.getResponseCode()!=200)throw new IOException("Thiết bị nhận không lưu được file");try(InputStream in=c.getInputStream()){byte[] b=new byte[1024];while(in.read(b)!=-1){}}return hex(hash.digest());
      }finally{t.connection=null;c.disconnect();}
    }
    synchronized void saveHistory(){try{JSONArray list=new JSONArray();for(Transfer t:transfers.values())if(Arrays.asList("completed","failed","cancelled","rejected","expired").contains(t.status)){JSONObject item=t.json();JSONArray out=new JSONArray();for(Uri uri:t.outputs)out.put(uri.toString());item.put("outputs",out);list.put(item);if(list.length()>=200)break;}File tmp=new File(activity.getFilesDir(),"history.tmp");try(FileOutputStream out=new FileOutputStream(tmp)){out.write(list.toString().getBytes(StandardCharsets.UTF_8));}if(!tmp.renameTo(new File(activity.getFilesDir(),"history.json")))throw new IOException("Không lưu được lịch sử");}catch(Exception ignored){}}
    void loadHistory(){try{File f=new File(activity.getFilesDir(),"history.json");byte[] bytes=new byte[(int)f.length()];try(DataInputStream in=new DataInputStream(new FileInputStream(f))){in.readFully(bytes);}JSONArray list=new JSONArray(new String(bytes,StandardCharsets.UTF_8));for(int i=0;i<list.length();i++){JSONObject o=list.getJSONObject(i);Transfer t=new Transfer();t.id=o.getString("id");t.direction=o.getString("direction");t.deviceName=o.getString("deviceName");t.status=o.getString("status");t.createdAt=o.getLong("createdAt");t.total=o.getLong("total");t.transferred=o.optLong("transferred");t.message=o.optString("message");JSONArray files=o.getJSONArray("files");for(int j=0;j<files.length();j++){JSONObject a=files.getJSONObject(j);Source src=new Source();src.id=a.getString("id");src.name=a.getString("name");src.size=a.getLong("size");t.files.add(src);}JSONArray out=o.optJSONArray("outputs");if(out!=null)for(int j=0;j<out.length();j++)t.outputs.add(Uri.parse(out.getString(j)));transfers.put(t.id,t);}}catch(Exception ignored){}}
    void addText(String text)throws Exception{byte[] bytes=text.getBytes(StandardCharsets.UTF_8);if(bytes.length==0||bytes.length>1048576)throw new IOException("Nội dung tối đa 1 MiB");File folder=new File(activity.getFilesDir(),"outbox");folder.mkdirs();File file=new File(folder,random()+".txt");try(FileOutputStream out=new FileOutputStream(file)){out.write(bytes);}Source f=new Source();f.id=random();f.name=text.trim().matches("https?://\\S+")?"Link.txt":"Ghi chú.txt";f.size=file.length();f.uri=Uri.fromFile(file);selected.add(f);}
    void zipTree(Uri tree)throws Exception{File dir=new File(activity.getFilesDir(),"outbox");dir.mkdirs();File zip=new File(dir,random()+".zip");Uri root=DocumentsContract.buildDocumentUriUsingTree(tree,DocumentsContract.getTreeDocumentId(tree));String name="Thư mục";try(Cursor c=resolver.query(root,new String[]{DocumentsContract.Document.COLUMN_DISPLAY_NAME},null,null,null)){if(c!=null&&c.moveToFirst())name=c.getString(0);}try(ZipOutputStream out=new ZipOutputStream(new FileOutputStream(zip))){zipChildren(tree,DocumentsContract.getTreeDocumentId(tree),clean(name),out,new int[]{0},0);}Source f=new Source();f.id=random();f.name=clean(name)+".zip";f.size=zip.length();f.uri=Uri.fromFile(zip);selected.add(f);}
    void zipChildren(Uri tree,String doc,String prefix,ZipOutputStream out,int[] count,int depth)throws Exception{if(depth>32)throw new IOException("Thư mục lồng quá sâu");Uri children=DocumentsContract.buildChildDocumentsUriUsingTree(tree,doc);try(Cursor c=resolver.query(children,new String[]{DocumentsContract.Document.COLUMN_DOCUMENT_ID,DocumentsContract.Document.COLUMN_DISPLAY_NAME,DocumentsContract.Document.COLUMN_MIME_TYPE},null,null,null)){while(c!=null&&c.moveToNext()){if(++count[0]>10000)throw new IOException("Thư mục tối đa 10.000 mục");String id=c.getString(0),name=prefix+"/"+clean(c.getString(1));if(DocumentsContract.Document.MIME_TYPE_DIR.equals(c.getString(2))){out.putNextEntry(new ZipEntry(name+"/"));out.closeEntry();zipChildren(tree,id,name,out,count,depth+1);}else{out.putNextEntry(new ZipEntry(name));try(InputStream in=resolver.openInputStream(DocumentsContract.buildDocumentUriUsingTree(tree,id))){byte[] buffer=new byte[131072];int n;while((n=in.read(buffer))!=-1)out.write(buffer,0,n);}out.closeEntry();}}}}
    void fail(Transfer t,Exception e){if(!t.status.equals("cancelled")){t.status="failed";t.message=e.getMessage()==null?"Kết nối bị gián đoạn":e.getMessage();}delete(t.folder);saveHistory();}
    void cancel(Transfer t,String message){if(t.status.equals("completed")||t.status.equals("failed")||t.status.equals("rejected")||t.status.equals("expired"))return;t.status="cancelled";t.message=message;if(t.connection!=null)t.connection.disconnect();try{if(t.socket!=null)t.socket.close();}catch(Exception ignored){}if(!t.busy)delete(t.folder);}
    static void delete(File f){if(f==null||!f.exists())return;if(f.isDirectory()){File[] kids=f.listFiles();if(kids!=null)for(File child:kids)delete(child);}f.delete();}
    void close(){saveHistory();running=false;try{if(uiServer!=null)uiServer.close();}catch(Exception ignored){}timer.shutdownNow();try{if(server!=null)server.close();}catch(Exception ignored){}if(udp!=null)udp.close();for(Transfer t:transfers.values()){if(t.connection!=null)t.connection.disconnect();try{if(t.socket!=null)t.socket.close();}catch(Exception ignored){}}workers.shutdownNow();if(wake.isHeld())wake.release();}
  }
}
