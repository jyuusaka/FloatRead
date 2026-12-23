package com.floatread.reader;

import java.io.*;
import java.nio.file.*;
import java.nio.charset.Charset;
import java.nio.charset.StandardCharsets;
import java.util.*;
import java.util.zip.*;
import org.json.JSONArray;

public final class MobileSmoke {
    private static void part(ZipOutputStream zip,String path,String body) throws Exception {
        zip.putNextEntry(new ZipEntry(path));
        zip.write(body.getBytes(StandardCharsets.UTF_8));
        zip.closeEntry();
    }
    public static void main(String[] args) throws Exception {
        Path root=Paths.get(args[0]);
        String code=new String(Files.readAllBytes(root.resolve("PrivateData/pair.txt")),StandardCharsets.UTF_8);
        String[] bad=code.split("\\|");
        bad[2]=bad[2].replaceAll(".","0");
        try { new Cloud(String.join("|",bad)).exchange("[]");throw new AssertionError("Wrong pin accepted"); }
        catch(javax.net.ssl.SSLException expected) {}
        Cloud cloud=new Cloud(code);
        List<Entry> rows=cloud.exchange("[]");
        Entry r=rows.get(0);
        File copy=root.resolve("renamed.txt").toFile();
        cloud.download(r.id,copy);
        Document txt=Document.load(copy,r.title,r.ext);
        if (txt.chapters.size()!=2 || txt.text.length()!=r.length || r.position(txt.text.length())!=12)
            throw new AssertionError("TXT offset");
        for(String enc:new String[]{"GB18030","UTF-16","UTF-8"}) {
            Files.write(copy.toPath(),"第一章\n测试中文\n第二章".getBytes(Charset.forName(enc)));
            if (Document.load(copy,"test","txt").chapters.size()!=2) throw new AssertionError(enc);
        }
        r.offset=3;
        r.updated=System.currentTimeMillis();
        File epub=root.resolve("mobile.epub").toFile();
        try (ZipOutputStream z=new ZipOutputStream(new FileOutputStream(epub))) {
            part(z,"META-INF/container.xml","<container><rootfiles><rootfile full-path='OPS/b.opf'/></rootfiles></container>");
            part(z,"OPS/b.opf","<package xmlns:dc='http://purl.org/dc/elements/1.1/'><metadata><dc:title>夜航</dc:title></metadata>"+
                "<manifest><item id='a' media-type='application/xhtml+xml' href='a.xhtml'/><item id='b' media-type='text/html' href='../b%20b.html'/></manifest>"+
                "<spine><itemref idref='b'/><itemref idref='a'/></spine></package>");
            part(z,"OPS/a.xhtml","<html><body><h1>归途</h1><p>日落</p></body></html>");
            part(z,"b b.html","<html><body><h1>晨间</h1><p>山&amp;水<br/>船</p></body></html>");
        }
        Document doc=Document.load(epub,"test","epub");
        if (!doc.title.equals("夜航") || doc.chapters.size()!=2) throw new AssertionError("EPUB");
        Entry item=new Entry(Document.id(epub),doc.title,"epub",doc.text.length());
        item.offset=doc.offsets.get(1);
        cloud.upload(epub,item.id);
        if (cloud.exchange(new JSONArray().put(r.json()).put(item.json()).toString()).size()!=2)
            throw new AssertionError("Mobile upload");
        System.out.println("PASS Android Java client certificate pin, TXT download, encodings, EPUB upload and progress");
    }
}
