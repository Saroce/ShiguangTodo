package io.github.saroce.shiguangtodo;

import android.annotation.SuppressLint;
import android.app.Activity;
import android.content.Intent;
import android.content.res.Configuration;
import android.graphics.Color;
import android.net.Uri;
import android.os.Bundle;
import android.util.AtomicFile;
import android.view.View;
import android.view.ViewGroup;
import android.webkit.JavascriptInterface;
import android.webkit.RenderProcessGoneDetail;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;

import org.json.JSONObject;

import java.io.ByteArrayInputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.util.HashMap;
import java.util.Locale;
import java.util.Map;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/** The only page with access to the bridge is bundled in this signed APK. */
@SuppressWarnings("deprecation") // Retain Android 8 compatibility for status bar and WebView controls.
public final class MainActivity extends Activity {
    private static final String HOST = "appassets.androidplatform.net";
    private static final String HOME = "https://" + HOST + "/index.html";
    private static final int IMPORT = 1, EXPORT = 2;
    private static final int MAX_DATA = 64 * 1024 * 1024;
    private static final Object DATA_LOCK = new Object();
    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private WebView web;
    private AtomicFile store;
    private String pendingExport;
    private boolean picking;

    @SuppressLint("SetJavaScriptEnabled")
    @Override public void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        store = new AtomicFile(new File(getFilesDir(), "data.json"));
        web = new WebView(this);
        WebSettings options = web.getSettings();
        options.setAllowContentAccess(false);
        options.setAllowFileAccess(false);
        options.setAllowFileAccessFromFileURLs(false);
        options.setAllowUniversalAccessFromFileURLs(false);
        options.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        options.setCacheMode(WebSettings.LOAD_NO_CACHE);
        options.setDomStorageEnabled(true);
        options.setJavaScriptEnabled(true);
        web.setWebChromeClient(new WebChromeClient());
        web.setWebViewClient(new WebViewClient() {
            @Override public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                return true;
            }
            @Override public WebResourceResponse shouldInterceptRequest(WebView view, WebResourceRequest request) {
                return asset(request);
            }
            @Override public void onPageFinished(WebView view, String url) {
                // Older Android installations may still be using their factory WebView.
                if (HOME.equals(url)) view.evaluateJavascript(
                        "if (!window.SGUI) document.getElementById('page').textContent="
                                + "'无法加载拾光 Todo。请更新 Android 系统 WebView 或 Chrome 后重试。';", null);
            }
            @Override public boolean onRenderProcessGone(WebView view, RenderProcessGoneDetail detail) {
                finish();
                return true;
            }
        });
        web.addJavascriptInterface(new Bridge(), "Android");
        setContentView(web);
        web.loadUrl(HOME);
    }

    private WebResourceResponse asset(WebResourceRequest request) {
        Uri uri = request.getUrl();
        String path = uri.getPath();
        if ("https".equals(uri.getScheme()) && HOST.equals(uri.getAuthority()) && "GET".equals(request.getMethod())
                && path != null && path.matches("/[a-zA-Z0-9_./-]+") && !path.contains("..")
                && (!request.isForMainFrame() || path.equals("/index.html"))) {
            try {
                Map<String, String> headers = new HashMap<>();
                headers.put("Cache-Control", "no-store");
                headers.put("X-Content-Type-Options", "nosniff");
                headers.put("Content-Security-Policy", "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; "
                        + "img-src 'self' data:; font-src 'self'; manifest-src 'self'; frame-src 'none'; "
                        + "frame-ancestors 'none'; form-action 'none'; base-uri 'none'");
                return new WebResourceResponse(mime(path), "UTF-8", 200, "OK", headers,
                        getAssets().open(path.substring(1)));
            } catch (IOException ignored) {}
        }
        // Never fall through to a network request, even for missing assets.
        return new WebResourceResponse("text/plain", "UTF-8", 404, "Not Found", null,
                new ByteArrayInputStream(new byte[0]));
    }

    private static String mime(String path) {
        if (path.endsWith(".html")) return "text/html";
        if (path.endsWith(".js")) return "application/javascript";
        if (path.endsWith(".css")) return "text/css";
        if (path.endsWith(".svg")) return "image/svg+xml";
        if (path.endsWith(".png")) return "image/png";
        if (path.endsWith(".webmanifest")) return "application/manifest+json";
        if (path.endsWith(".json")) return "application/json";
        if (path.endsWith(".woff2")) return "font/woff2";
        return "application/octet-stream";
    }

    @Override public void onBackPressed() {
        web.evaluateJavascript("!!(window.mobileBack && window.mobileBack())", value -> {
            if (!"true".equals(value) && !isFinishing() && !isDestroyed()) moveTaskToBack(true);
        });
    }

    @Override public void onConfigurationChanged(Configuration configuration) {
        super.onConfigurationChanged(configuration);
        callback("mobileThemeChanged", "");
    }

    private void updateBars(boolean dark) {
        if (isFinishing() || isDestroyed()) return;
        getWindow().setStatusBarColor(dark ? Color.rgb(18, 27, 26) : Color.rgb(244, 246, 243));
        getWindow().setNavigationBarColor(dark ? Color.rgb(28, 41, 39) : Color.WHITE);
        int flags = View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR | View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR;
        View decor = getWindow().getDecorView();
        int current = decor.getSystemUiVisibility();
        decor.setSystemUiVisibility(dark ? current & ~flags : current | flags);
    }

    @Override protected void onPause() {
        web.onPause();
        super.onPause();
    }

    @Override protected void onResume() {
        super.onResume();
        web.onResume();
    }

    @Override protected void onDestroy() {
        worker.shutdownNow();
        if (web.getParent() instanceof ViewGroup) ((ViewGroup) web.getParent()).removeView(web);
        web.removeJavascriptInterface("Android");
        web.destroy();
        super.onDestroy();
    }

    private static String quote(String value) {
        if (value == null) return "null";
        return JSONObject.quote(value).replace("\u2028", "\\u2028").replace("\u2029", "\\u2029");
    }
    private void callback(String function, String args) {
        runOnUiThread(() -> {
            if (!isFinishing() && !isDestroyed()) {
                web.evaluateJavascript("window." + function + " && window." + function + "(" + args + ")", null);
            }
        });
    }

    private final class Bridge {
        @JavascriptInterface public boolean systemDark() {
            int mode = getResources().getConfiguration().uiMode & Configuration.UI_MODE_NIGHT_MASK;
            return mode == Configuration.UI_MODE_NIGHT_YES;
        }
        @JavascriptInterface public void setDark(boolean dark) {
            runOnUiThread(() -> updateBars(dark));
        }
        @JavascriptInterface public String readData() {
            synchronized (DATA_LOCK) {
                try (InputStream input = store.openRead()) {
                    return SyncClient.read(input, MAX_DATA);
                } catch (IOException error) {
                    File file = store.getBaseFile();
                    return file.exists() || new File(file + ".bak").exists() ? null : "";
                }
            }
        }
        @JavascriptInterface public boolean writeData(String json) {
            if (json == null || json.isEmpty() || json.length() > MAX_DATA) return false;
            byte[] bytes = json.getBytes(StandardCharsets.UTF_8);
            if (bytes.length > MAX_DATA) return false;
            synchronized (DATA_LOCK) {
                FileOutputStream output = null;
                try {
                    output = store.startWrite();
                    output.write(bytes);
                    output.getFD().sync();
                    store.finishWrite(output);
                    return true;
                } catch (IOException error) {
                    if (output != null) store.failWrite(output);
                    return false;
                }
            }
        }
        @JavascriptInterface public void exportText(String name, String text) {
            runOnUiThread(() -> pick(EXPORT, name, text));
        }
        @JavascriptInterface public void importText() {
            runOnUiThread(() -> pick(IMPORT, null, null));
        }
        @JavascriptInterface public void enableNotifications() {
            runOnUiThread(() -> Reminders.enable(MainActivity.this));
        }
        @JavascriptInterface public boolean notificationsEnabled() {
            return Reminders.enabled(MainActivity.this);
        }
        @JavascriptInterface public boolean schedule(String json) {
            return Reminders.schedule(MainActivity.this, json);
        }
        @JavascriptInterface public void request(String id, String baseUrl, String pin, String path,
                                                 String token, String body) {
            worker.execute(() -> {
                SyncClient.Result result = SyncClient.post(baseUrl, pin, path, token, body);
                callback("mobileResponse", quote(id) + "," + result.status + "," + quote(result.text));
            });
        }
    }

    private void fileResult(String error, String text) {
        callback("mobileFile", quote(error) + "," + quote(text));
    }
    private void pick(int operation, String name, String text) {
        if (picking || isFinishing() || isDestroyed()) {
            fileResult("请先完成上一次文件操作", null);
            return;
        }
        boolean exporting = operation == EXPORT;
        Intent picker = new Intent(exporting ? Intent.ACTION_CREATE_DOCUMENT : Intent.ACTION_OPEN_DOCUMENT);
        picker.addCategory(Intent.CATEGORY_OPENABLE);
        boolean csv = name != null && name.toLowerCase(Locale.ROOT).endsWith(".csv");
        picker.setType(exporting ? (csv ? "text/csv" : "application/json") : "*/*");
        if (exporting) {
            if (text == null) { fileResult("没有可导出的数据", null); return; }
            pendingExport = text;
            picker.putExtra(Intent.EXTRA_TITLE, name == null ? "Shiguang.json" : name.replaceAll("[/\\\\]", "_"));
        }
        picking = true;
        try {
            startActivityForResult(picker, operation);
        } catch (RuntimeException error) {
            pendingExport = null;
            picking = false;
            fileResult("无法打开系统文件选择器", null);
        }
    }
    @Override protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        if (!picking || (request != IMPORT && request != EXPORT)) return;
        picking = false;
        String text = pendingExport;
        pendingExport = null;
        Uri uri = data == null ? null : data.getData();
        if (result != RESULT_OK || uri == null) { fileResult("已取消", null); return; }
        if (!"content".equals(uri.getScheme())) { fileResult("无法访问这个文件", null); return; }
        worker.execute(() -> {
            try {
                String imported = null;
                if (request == EXPORT) {
                    try (OutputStream stream = getContentResolver().openOutputStream(uri, "wt")) {
                        if (stream == null || text == null) throw new IOException();
                        stream.write(text.getBytes(StandardCharsets.UTF_8));
                    }
                } else {
                    try (InputStream stream = getContentResolver().openInputStream(uri)) {
                        if (stream == null) throw new IOException();
                        imported = SyncClient.read(stream, MAX_DATA);
                    }
                }
                fileResult(null, imported);
            } catch (IOException | SecurityException | IllegalArgumentException error) {
                fileResult(request == EXPORT ? "导出失败，请检查剩余空间和文件权限" :
                        "读取失败，请选择不超过 64 MiB 的 UTF-8 文件", null);
            }
        });
    }
}
