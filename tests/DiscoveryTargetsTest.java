package app.neardrop;
import java.util.*;
public class DiscoveryTargetsTest {
    static void check(boolean value){if(!value)throw new AssertionError();}
    public static void main(String[] args){
        Set<String> targets=DiscoveryTargets.of(Arrays.asList("192.168.1.5","192.168.1.5","8.8.8.8","127.0.0.1","172.31.1.2","172.32.1.2","192.168.1.999",null));
        check(targets.size()==4);check(targets.contains("239.255.77.77"));check(targets.contains("255.255.255.255"));check(targets.contains("192.168.1.5"));check(targets.contains("172.31.1.2"));
        List<String> many=new ArrayList<>();for(int i=1;i<200;i++)many.add("10.1.1."+i);
        check(DiscoveryTargets.of(many).size()==18);
        check(DiscoveryTargets.of(Collections.emptyList()).size()==2);
        System.out.println("PASS: bounded LAN unicast targets, deduplication, invalid/public IP rejection, empty discovery.");
    }
}
