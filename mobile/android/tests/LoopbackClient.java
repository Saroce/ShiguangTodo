package io.github.saroce.shiguangtodo;

import java.io.BufferedReader;
import java.io.IOException;
import java.io.InputStreamReader;
import java.io.OutputStreamWriter;
import java.net.InetSocketAddress;
import java.net.Proxy;
import java.net.ProxySelector;
import java.net.SocketAddress;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.util.Collections;
import java.util.List;

/** The JVM runs the APK's unchanged HTTPS client against an isolated local server. */
public final class LoopbackClient {
    public static void main(String[] args) throws Exception {
        String[] valid = {"192.168.44.20", "172.16.0.1", "172.31.0.1", "10.2.3.4"};
        String[] invalid = {"172.15.0.1", "172.32.0.1", "192.168.1.256", "10.02.3.4", "10.0", "example.com"};
        for (String host : valid) if (!SyncClient.privateIPv4(host)) throw new AssertionError(host);
        for (String host : invalid) if (SyncClient.privateIPv4(host)) throw new AssertionError(host);
        Proxy proxy = new Proxy(Proxy.Type.HTTP, new InetSocketAddress("127.0.0.1", Integer.parseInt(args[0])));
        ProxySelector.setDefault(new ProxySelector() {
            public List<Proxy> select(URI uri) {
                if (!"192.168.44.20".equals(uri.getHost())) throw new IllegalArgumentException();
                return Collections.singletonList(proxy);
            }
            public void connectFailed(URI uri, SocketAddress dst, IOException error) {
                throw new IllegalStateException("Local fixture is unavailable");
            }
        });
        BufferedReader in = new BufferedReader(new InputStreamReader(System.in, StandardCharsets.UTF_8));
        OutputStreamWriter out = new OutputStreamWriter(System.out, StandardCharsets.UTF_8);
        String line;
        while ((line = in.readLine()) != null) {
            String[] argsIn = line.split("\t", 5);
            SyncClient.Result result = SyncClient.post(argsIn[0], argsIn[1], argsIn[2], argsIn[3], argsIn[4]);
            out.write(result.status + "\t" + result.text + "\n");
            out.flush();
        }
    }
}
