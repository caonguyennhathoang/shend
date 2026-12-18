package app.neardrop;
import java.util.*;

/** Small, bounded set of LAN discovery destinations, independent of Android UI. */
final class DiscoveryTargets {
    static Set<String> of(Collection<String> recentHosts){
        Set<String> targets=new LinkedHashSet<>();
        targets.add("239.255.77.77");targets.add("255.255.255.255");
        for(String host:recentHosts){
            if(targets.size()>=18)break;
            if(privateIPv4(host))targets.add(host);
        }
        return targets;
    }
    static boolean privateIPv4(String host){
        if(host==null)return false;
        String[] parts=host.split("\\.",-1);if(parts.length!=4)return false;
        int[] a=new int[4];
        try{for(int i=0;i<4;i++){if(!parts[i].matches("[0-9]{1,3}"))return false;a[i]=Integer.parseInt(parts[i]);if(a[i]>255)return false;}}catch(NumberFormatException e){return false;}
        return a[0]==10||(a[0]==192&&a[1]==168)||(a[0]==172&&a[1]>=16&&a[1]<=31)||(a[0]==169&&a[1]==254);
    }
}
