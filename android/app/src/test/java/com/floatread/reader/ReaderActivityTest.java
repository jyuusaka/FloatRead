package com.floatread.reader;

import android.view.View;
import android.view.ViewGroup;
import android.widget.*;
import java.lang.reflect.Field;
import java.nio.file.Files;
import java.nio.charset.StandardCharsets;
import static org.junit.Assert.*;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.Robolectric;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.annotation.Config;
import org.robolectric.annotation.GraphicsMode;
import org.robolectric.annotation.SQLiteMode;

@RunWith(RobolectricTestRunner.class)
@Config(sdk=35, manifest=Config.NONE)
@GraphicsMode(GraphicsMode.Mode.LEGACY)
@SQLiteMode(SQLiteMode.Mode.LEGACY)
public class ReaderActivityTest {
    private Object get(MainActivity activity,String field) throws Exception {
        Field f=MainActivity.class.getDeclaredField(field);
        f.setAccessible(true);
        return f.get(activity);
    }

    private TextView find(View view,String label) {
        if (view instanceof TextView && label.contentEquals(((TextView)view).getText())) return (TextView)view;
        if (view instanceof ViewGroup) {
            ViewGroup g=(ViewGroup)view;
            for (int i=0; i<g.getChildCount(); i++) {
                TextView child=find(g.getChildAt(i),label);
                if (child!=null) return child;
            }
        }
        return null;
    }

    @Test public void shelfReadingAndPersistence() throws Exception {
        try (var controller=Robolectric.buildActivity(MainActivity.class).create().start().resume()) {
            MainActivity a=controller.get();
            LinearLayout root=(LinearLayout)get(a,"root");
            assertNotNull(find(root,"书架"));
            assertNotNull(find(root,"选择书籍"));
            find(root,"浅色").performClick();
            assertNotNull(find(root,"深色"));
            Library lib=(Library)get(a,"library");
            String id="a".repeat(64);
            String sample="第一章 清晨\n"+"云层间的山顶。\n".repeat(50)+"第二章 夜色\n"+"明月。\n".repeat(50);
            Files.write(lib.file(id).toPath(),sample.getBytes(StandardCharsets.UTF_8));
            Document doc=Document.load(lib.file(id),"测试","txt");
            Entry book=new Entry(id,doc.title,"txt",sample.length());
            lib.books.put(id,book);
            lib.save();
            for (String k:new String[]{"book","doc"}) {
                Field f=MainActivity.class.getDeclaredField(k);
                f.setAccessible(true);
                f.set(a,k.equals("book")?book:doc);
            }
            var show=MainActivity.class.getDeclaredMethod("showReader");
            show.setAccessible(true); show.invoke(a);
            root.measure(View.MeasureSpec.makeMeasureSpec(1080,View.MeasureSpec.EXACTLY),
                    View.MeasureSpec.makeMeasureSpec(2100,View.MeasureSpec.EXACTLY));
            root.layout(0,0,1080,2100);
            assertTrue(((ListView)get(a,"list")).getChildCount()>0);
            find(root,"下一章").performClick();
            assertEquals(sample.indexOf("第二章"),book.offset);
            find(root,"‹ 书架").performClick();
            assertNotNull(find(root,"书架"));
            Library reopened=new Library(a);
            assertEquals(book.offset,reopened.books.get(id).offset);
            assertFalse(reopened.books.get(id).shared);
        }
    }
    @Test public void automaticExchangeWhileReading() throws Exception {
        String path=System.getProperty("floatread.testPair");
        org.junit.Assume.assumeNotNull(path);
        String code=Files.readString(java.nio.file.Path.of(path));
        assertTrue(code.startsWith("FR1|127.0.0.1:"));
        try (var controller=Robolectric.buildActivity(MainActivity.class).create().start()) {
            MainActivity a=controller.get();
            Library lib=(Library)get(a,"library");
            lib.cloud=new Cloud(code);
            var peer=new Cloud(code);
            var looper=org.robolectric.Shadows.shadowOf(android.os.Looper.getMainLooper());
            var executor=(java.util.concurrent.ExecutorService)get(a,"worker");
            controller.resume();
            looper.idle();
            executor.submit(()->{}).get(15,java.util.concurrent.TimeUnit.SECONDS);
            looper.idle();
            assertTrue((String)get(a,"message"),lib.books.size()>=2);
            Entry r=lib.books.values().stream().filter(e->e.ext.equals("epub")).findFirst().get();
            assertTrue(r.offset>0);
            var open=MainActivity.class.getDeclaredMethod("open",Entry.class);
            open.setAccessible(true); open.invoke(a,r);
            executor.submit(()->{}).get(15,java.util.concurrent.TimeUnit.SECONDS);
            looper.idle();
            LinearLayout root=(LinearLayout)get(a,"root");
            assertNotNull((String)get(a,"message"),find(root,"上一章"));
            find(root,"上一章").performClick();
            looper.idleFor(java.time.Duration.ofSeconds(2));
            executor.submit(()->{}).get(15,java.util.concurrent.TimeUnit.SECONDS);
            looper.idle();
            assertEquals(0,peer.exchange("[]").stream().filter(e->e.id.equals(r.id)).findFirst().get().offset);
        }
    }
}
