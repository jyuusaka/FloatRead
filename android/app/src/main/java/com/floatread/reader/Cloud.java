package com.floatread.reader;

import java.io.*;
import java.net.*;
import java.security.*;
import java.security.cert.*;
import javax.net.ssl.*;
import java.nio.charset.StandardCharsets;
import java.util.*;
import org.json.*;

final class Cloud {
    final String address;
    final String pin;
    private final String token;
    private final SSLSocketFactory sockets;

    Cloud(String code) throws Exception {
        String[] parts=code.trim().split("\\|",-1);
        if (parts.length!=4 || !"FR1".equals(parts[0]) ||
                !parts[1].matches("(?:[0-9]{1,3}\\.){3}[0-9]{1,3}:[0-9]{4,5}") ||
                !parts[2].matches("[A-F0-9]{64}") || !parts[3].matches("[a-f0-9]{64}"))
            throw new IOException("配对码格式有误");
        address=parts[1];
        pin=parts[2];
        token=parts[3];
        // Trust this specific private server only. Keep hostname verification enabled.
        SSLContext tls=SSLContext.getInstance("TLS");
        tls.init(null,new TrustManager[]{new X509TrustManager() {
            public X509Certificate[] getAcceptedIssuers() { return new X509Certificate[0]; }
            public void checkClientTrusted(X509Certificate[] chain,String auth) throws CertificateException {
                throw new CertificateException("拒绝客户端证书");
            }
            public void checkServerTrusted(X509Certificate[] chain,String auth) throws CertificateException {
                if (chain==null || chain.length==0) throw new CertificateException("缺少服务器证书");
                chain[0].checkValidity();
                try {
                    byte[] digest=MessageDigest.getInstance("SHA-256").digest(chain[0].getEncoded());
                    StringBuilder s=new StringBuilder();
                    for (byte b:digest) s.append(Integer.toHexString(256+(b&255)).substring(1));
                    if (!pin.equalsIgnoreCase(s.toString())) throw new CertificateException("服务器证书不匹配");
                } catch (NoSuchAlgorithmException e) { throw new CertificateException(e); }
            }
        }},null);
        sockets=tls.getSocketFactory();
    }

    private HttpsURLConnection connect(String method,String path) throws Exception {
        URL url=new URL("https://"+address+"/v1/"+path);
        HttpsURLConnection c=(HttpsURLConnection)url.openConnection(Proxy.NO_PROXY);
        c.setSSLSocketFactory(sockets);
        c.setConnectTimeout(10000);
        c.setReadTimeout(45000);
        c.setInstanceFollowRedirects(false);
        c.setRequestMethod(method);
        c.setUseCaches(false);
        c.setRequestProperty("Authorization","Bearer "+token);
        return c;
    }

    private static void check(HttpURLConnection c) throws IOException {
        int status=c.getResponseCode();
        if (status==401) throw new IOException("配对码已失效");
        if (status<200 || status>=300) throw new IOException("同步服务返回 "+status);
    }

    static void copy(InputStream source,OutputStream target,int limit) throws IOException {
        byte[] buf=new byte[32768];
        int count=0;
        for (int n;(n=source.read(buf))!=-1;) {
            if ((count+=n)>limit) throw new IOException("文件超出大小限制");
            target.write(buf,0,n);
        }
    }

    List<Entry> exchange(String payload) throws Exception {
        HttpsURLConnection c=connect("POST","sync");
        try {
            byte[] body=payload.getBytes(StandardCharsets.UTF_8);
            c.setRequestProperty("Content-Type","application/json");
            c.setDoOutput(true);
            c.setFixedLengthStreamingMode(body.length);
            try(OutputStream out=c.getOutputStream()) { out.write(body); }
            check(c);
            ByteArrayOutputStream data=new ByteArrayOutputStream();
            try(InputStream in=c.getInputStream()) { copy(in,data,4194304); }
            JSONArray array=new JSONArray(data.toString("UTF-8"));
            List<Entry> result=new ArrayList<>();
            for (int i=0;i<array.length();i++) result.add(new Entry(array.getJSONObject(i)));
            return result;
        } finally { c.disconnect(); }
    }

    void upload(File file,String id) throws Exception {
        HttpsURLConnection c=connect("PUT","books/"+id);
        try {
            c.setDoOutput(true);
            c.setFixedLengthStreamingMode(file.length());
            try(InputStream in=new FileInputStream(file); OutputStream out=c.getOutputStream()) {
                copy(in,out,Document.MAX_FILE);
            }
            check(c);
        } finally { c.disconnect(); }
    }

    void download(String id,File file) throws Exception {
        HttpsURLConnection c=connect("GET","books/"+id);
        File temp=File.createTempFile("download",".tmp",file.getParentFile());
        try {
            check(c);
            try(InputStream in=c.getInputStream(); OutputStream out=new FileOutputStream(temp)) {
                copy(in,out,Document.MAX_FILE);
            }
            if (!id.equals(Document.id(temp))) throw new IOException("文件校验失败");
            if (!temp.renameTo(file)) throw new IOException("存储失败");
        } finally { c.disconnect(); temp.delete(); }
    }
}
