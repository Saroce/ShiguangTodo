package io.github.saroce.shiguangtodo;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpRetryException;
import java.net.SocketTimeoutException;
import java.net.URI;
import java.net.URL;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.security.MessageDigest;
import java.security.cert.CertificateException;
import java.security.cert.X509Certificate;

import javax.net.ssl.HttpsURLConnection;
import javax.net.ssl.SSLContext;
import javax.net.ssl.SSLException;
import javax.net.ssl.SSLPeerUnverifiedException;
import javax.net.ssl.TrustManager;
import javax.net.ssl.X509TrustManager;

/** No global TLS policy changes. A LAN certificate pin applies only to that single request. */
final class SyncClient {
    private static final int LIMIT = 24 * 1024 * 1024;
    static final class Result {
        final int status;
        final String text;
        Result(int status, String text) { this.status = status; this.text = text; }
    }
    static boolean privateIPv4(String host) {
        if (host == null || !host.matches("([0-9]{1,3}\\.){3}[0-9]{1,3}")) return false;
        String[] parts = host.split("\\.");
        for (String part : parts) {
            if ((part.startsWith("0") && part.length() > 1) || Integer.parseInt(part) > 255) return false;
        }
        int a = Integer.parseInt(parts[0]), b = Integer.parseInt(parts[1]);
        return a == 10 || (a == 172 && b >= 16 && b <= 31) || (a == 192 && b == 168);
    }
    static Result post(String base, String pin, String path, String token, String body) {
        HttpsURLConnection connection = null;
        try {
            if (base == null || pin == null || token == null || body == null || path == null
                    || !path.matches("/v1/(login|sync|logout|register)")
                    || !token.matches("[!-~]{0,4096}") || !pin.matches("[0-9a-f]{32}"))
                return new Result(0, "无效的同步请求或证书指纹");
            URI address = URI.create(base);
            if (!"https".equals(address.getScheme()) || !privateIPv4(address.getHost())
                    || address.getUserInfo() != null || address.getQuery() != null || address.getFragment() != null
                    || address.getPort() == 0 || address.getPort() > 65535 || !address.getPath().matches("/?"))
                return new Result(0, "请填写 HTTPS 局域网地址和端口");
            URL target = address.resolve(path).toURL();
            byte[] payload = body.getBytes(StandardCharsets.UTF_8);
            if (payload.length > LIMIT) throw new TooLarge();
            connection = (HttpsURLConnection) target.openConnection();
            usePinnedCertificate(connection, pin);
            connection.setConnectTimeout(10000);
            connection.setReadTimeout(30000);
            connection.setRequestMethod("POST");
            connection.setUseCaches(false);
            connection.setInstanceFollowRedirects(false);
            connection.setDoOutput(true);
            // Buffer small requests to preserve the JSON body on HTTP 401 in URLConnection.
            if (payload.length > 65536) connection.setFixedLengthStreamingMode(payload.length);
            connection.setRequestProperty("Content-Type", "application/json; charset=utf-8");
            connection.setRequestProperty("Accept", "application/json");
            if (!token.isEmpty()) connection.setRequestProperty("Authorization", "Bearer " + token);
            try (OutputStream stream = connection.getOutputStream()) {
                stream.write(payload);
            }
            int status = connection.getResponseCode();
            if (status >= 300 && status < 400) return new Result(0, "服务器要求重定向，已阻止");
            if (connection.getContentLengthLong() > LIMIT) throw new TooLarge();
            try (InputStream stream = status >= 400 ? connection.getErrorStream() : connection.getInputStream()) {
                return new Result(status, stream == null ? "" : read(stream, LIMIT));
            }
        } catch (HttpRetryException error) {
            if (error.responseCode() == 401) return new Result(401, "{\"error\":\"登录信息无效，请重新登录\"}");
            return new Result(0, "服务器要求重新提交，已阻止");
        } catch (TooLarge error) {
            return new Result(0, "同步数据超过 24 MiB");
        } catch (SocketTimeoutException error) {
            return new Result(0, "同步超时，请检查网络后重试");
        } catch (SSLException | GeneralSecurityException error) {
            return new Result(0, "无法验证服务器证书，请核对地址、指纹和系统时间");
        } catch (IOException error) {
            return new Result(0, "无法连接同步服务，请检查地址、网络和服务状态");
        } catch (RuntimeException error) {
            return new Result(0, "同步请求失败，请检查服务地址和登录信息");
        } finally {
            if (connection != null) connection.disconnect();
        }
    }

    private static void usePinnedCertificate(HttpsURLConnection connection, String pin)
            throws GeneralSecurityException {
        byte[] expected = new byte[16];
        for (int i = 0; i < expected.length; ++i)
            expected[i] = (byte) Integer.parseInt(pin.substring(2 * i, 2 * i + 2), 16);
        X509TrustManager manager = new X509TrustManager() {
            public X509Certificate[] getAcceptedIssuers() { return new X509Certificate[0]; }
            public void checkClientTrusted(X509Certificate[] chain, String auth) throws CertificateException {
                throw new CertificateException("Client certificates are not accepted");
            }
            public void checkServerTrusted(X509Certificate[] chain, String auth) throws CertificateException {
                if (chain == null || chain.length == 0 || !matches(chain[0], expected))
                    throw new CertificateException("Unexpected sync certificate");
            }
        };
        SSLContext context = SSLContext.getInstance("TLS");
        context.init(null, new TrustManager[]{manager}, null);
        connection.setSSLSocketFactory(context.getSocketFactory());
        connection.setHostnameVerifier((host, session) -> {
            try {
                return matches((X509Certificate) session.getPeerCertificates()[0], expected);
            } catch (SSLPeerUnverifiedException | CertificateException error) { return false; }
        });
    }
    private static boolean matches(X509Certificate certificate, byte[] expected) throws CertificateException {
        certificate.checkValidity();
        try {
            byte[] hash = MessageDigest.getInstance("SHA-256").digest(certificate.getEncoded());
            byte[] prefix = new byte[expected.length];
            System.arraycopy(hash, 0, prefix, 0, prefix.length);
            return MessageDigest.isEqual(expected, prefix);
        } catch (GeneralSecurityException error) {
            throw new CertificateException(error);
        }
    }
    private static final class TooLarge extends IOException {}
    static String read(InputStream input, int limit) throws IOException {
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();
        byte[] buffer = new byte[16384];
        int count;
        while ((count = input.read(buffer)) != -1) {
            if (bytes.size() + count > limit) throw new TooLarge();
            bytes.write(buffer, 0, count);
        }
        return StandardCharsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(bytes.toByteArray())).toString();
    }
}
