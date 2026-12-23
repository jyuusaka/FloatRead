package com.floatread.reader;

import org.jsoup.Jsoup;
import org.jsoup.nodes.Element;
import org.jsoup.nodes.Node;
import org.jsoup.nodes.TextNode;
import org.jsoup.parser.Parser;

import java.io.*;
import java.net.URI;
import java.nio.ByteBuffer;
import java.nio.charset.*;
import java.security.MessageDigest;
import java.util.*;
import java.util.regex.Pattern;
import java.util.zip.ZipEntry;
import java.util.zip.ZipFile;

/** All positions are offsets in normalized UTF-16 text, as on Windows. */
final class Document {
    static final int MAX_FILE = 64 * 1024 * 1024;
    static final int MAX_TEXT = 24 * 1024 * 1024;
    private static final Pattern HEADING = Pattern.compile(
        "^(第[零〇一二三四五六七八九十百千万两壹贰叁肆伍陆柒捌玖拾\\d]+[章节卷回部篇集]|卷[零一二三四五六七八九十百\\d]+|序章|楔子|尾声|后记|番外|chapter\\s+[\\divxlcdm]+\\b)",
        Pattern.CASE_INSENSITIVE);
    String title;
    String text;
    final List<String> chapters = new ArrayList<>();
    final List<Integer> offsets = new ArrayList<>();
    final List<Integer> rows = new ArrayList<>();

    static Document load(File file, String title, String ext) throws Exception {
        if (file.length() > MAX_FILE) throw new IOException("文件超过 64 MB");
        Document doc = new Document();
        doc.title = title;
        if ("epub".equals(ext)) doc.epub(file);
        else if ("txt".equals(ext)) doc.txt(file);
        else throw new IOException("只支持 TXT 和 EPUB");
        if (doc.text.isEmpty()) throw new IOException("没有可阅读的正文");
        if (doc.text.length() > MAX_TEXT) throw new IOException("正文超过手机端容量限制");
        doc.index();
        return doc;
    }

    static String id(File file) throws Exception {
        MessageDigest hash = MessageDigest.getInstance("SHA-256");
        try (InputStream in = new FileInputStream(file)) {
            byte[] buf = new byte[65536];
            for (int n; (n=in.read(buf))!=-1;) hash.update(buf, 0, n);
        }
        StringBuilder hex = new StringBuilder();
        for (byte b : hash.digest()) hex.append(Integer.toHexString((b & 255) + 256).substring(1));
        return hex.toString();
    }

    private void txt(File file) throws IOException {
        byte[] b = new byte[(int)file.length()];
        try (DataInputStream in = new DataInputStream(new FileInputStream(file))) { in.readFully(b); }
        int le=0, be=0;
        for (int i=1; i<Math.min(b.length,4096); i+=2) {
            if (b[i]==0 && b[i-1]>0) le++;
            if (b[i-1]==0 && b[i]>0) be++;
        }
        if (b.length>=2 && ((b[0]==-1 && b[1]==-2) || (b[0]==-2 && b[1]==-1)))
            text = new String(b, StandardCharsets.UTF_16);
        else if (le>=2 && le>be*3) text = new String(b, StandardCharsets.UTF_16LE);
        else if (be>=2 && be>le*3) text = new String(b, StandardCharsets.UTF_16BE);
        else {
            try { text=StandardCharsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(b)).toString(); }
            catch (CharacterCodingException e) { text=new String(b,Charset.forName("GB18030")); }
        }
        if (text.startsWith("\ufeff")) text=text.substring(1);
        text=text.replace("\r\n","\n").replace('\r','\n').replace('\f','\n')
            .replace('\u0085','\n').replace('\u2028','\n').replace('\u2029','\n');
    }

    private void index() throws IOException {
        boolean scan=offsets.isEmpty();
        int end=0;
        for (int start=0; start<text.length();) {
            if (rows.size()>=500000) throw new IOException("段落数量超出限制");
            rows.add(start);
            if (start>=end) {
                end=text.indexOf('\n', start);
                if (end<0) end=text.length();
                if (scan && end-start<=128) {
                    String line=text.substring(start,end).replace('\u3000',' ').trim();
                    if (line.length()<=96 && HEADING.matcher(line).find()) {
                        offsets.add(start); chapters.add(line);
                    }
                }
            }
            if (end-start<=512) start=end+1;
            else {
                start+=512;
                if (Character.isLowSurrogate(text.charAt(start))) start++;
            }
        }
        if (offsets.isEmpty() || offsets.get(0)!=0) { offsets.add(0,0); chapters.add(0,"开篇"); }
    }

    static int floor(List<Integer> keys,int offset) {
        int i=Collections.binarySearch(keys,offset);
        return i>=0 ? i : Math.max(0,-i-2);
    }

    String row(int index) {
        int start=rows.get(index);
        int end=index+1<rows.size()?rows.get(index+1):text.length();
        if (end>start && text.charAt(end-1)=='\n') end--;
        return text.substring(start,end);
    }

    private long budget=96L*1024*1024;

    private Element parse(ZipFile zip,String path,boolean xml) throws IOException {
        ZipEntry entry=zip.getEntry(path);
        if (entry==null || entry.getSize()<0 || entry.getSize()>8*1024*1024 || (budget-=entry.getSize())<0)
            throw new IOException("EPUB 章节缺失或过大");
        try (InputStream in=zip.getInputStream(entry)) {
            byte[] bytes=new byte[(int)entry.getSize()];
            new DataInputStream(in).readFully(bytes);
            return Jsoup.parse(new String(bytes,StandardCharsets.UTF_8),"",xml?Parser.xmlParser():Parser.htmlParser());
        }
    }

    private void epub(File file) throws Exception {
        try (ZipFile zip=new ZipFile(file)) {
            Element root=parse(zip,"META-INF/container.xml",true).selectFirst("rootfile");
            if (root==null) throw new IOException("未找到 EPUB 书目");
            String opf=root.attr("full-path");
            Element pkg=parse(zip,opf,true);
            Element name=pkg.selectFirst("metadata > *|title, metadata > title");
            if (name!=null && !name.text().isEmpty()) title=name.text();
            Map<String,String> manifest=new HashMap<>();
            for (Element item:pkg.select("manifest > item")) {
                String type=item.attr("media-type");
                if ("application/xhtml+xml".equals(type) || "text/html".equals(type))
                    manifest.put(item.id(),item.attr("href"));
            }
            URI base=new URI(null,null,"/"+opf,null);
            StringBuilder all=new StringBuilder();
            for (Element ref:pkg.select("spine > itemref")) {
                String href=manifest.get(ref.attr("idref"));
                if (href==null || href.isEmpty()) continue;
                URI uri=base.resolve(href.replace(" ","%20"));
                if (uri.isAbsolute() || uri.getHost()!=null || !uri.getPath().startsWith("/")) continue;
                Element html=parse(zip,uri.getPath().substring(1),false);
                StringBuilder page=new StringBuilder();
                extract(html.selectFirst("body"),page,0);
                String body=page.toString().trim();
                if (body.isEmpty()) continue;
                if (all.length()+body.length()>MAX_TEXT) throw new IOException("EPUB 正文过大");
                Element h=html.selectFirst("h1,h2,h3");
                if (h==null) h=html.selectFirst("title");
                chapters.add(h==null || h.text().isEmpty()?"第 "+(chapters.size()+1)+" 节":h.text());
                offsets.add(all.length());
                all.append(body).append('\n');
            }
            text=all.toString();
        }
    }

    private static final Set<String> SKIP=new HashSet<>(Arrays.asList("head","style","script","nav","rt","noscript"));
    private static final Set<String> BLOCK=new HashSet<>(Arrays.asList("p","div","li","section","h1","h2","h3","h4","blockquote"));
    private static void extract(Node node,StringBuilder out,int depth) {
        if (node==null || depth>256 || SKIP.contains(node.nodeName())) return;
        boolean needsBreak=out.length()>0 && out.charAt(out.length()-1)!='\n';
        if (node instanceof TextNode) {
            String s=((TextNode)node).getWholeText().replace("\r\n"," ").replace('\r',' ').replace('\n',' ');
            if (!s.trim().isEmpty()) out.append(s);
            else if (needsBreak) out.append(' ');
            return;
        }
        boolean block=BLOCK.contains(node.nodeName());
        if (block && needsBreak) out.append('\n');
        for (Node child:node.childNodes()) extract(child,out,depth+1);
        if ("br".equals(node.nodeName()) || (block && out.length()>0 && out.charAt(out.length()-1)!='\n'))
            out.append('\n');
    }
}
