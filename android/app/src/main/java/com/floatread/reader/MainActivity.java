package com.floatread.reader;

import android.app.*;
import android.content.*;
import android.database.Cursor;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.*;
import android.provider.OpenableColumns;
import android.text.*;
import android.view.*;
import android.widget.*;
import java.io.*;
import java.text.SimpleDateFormat;
import java.util.*;
import java.util.concurrent.*;
import java.util.function.Consumer;
import org.json.JSONArray;

public final class MainActivity extends Activity {
    private final ExecutorService worker=Executors.newSingleThreadExecutor();
    private final Handler main=new Handler(Looper.getMainLooper());
    private Library library;
    private SharedPreferences prefs;
    private LinearLayout root, header, footer;
    private TextView status, chapter, percent;
    private ListView list;
    private SeekBar seek;
    private Document doc;
    private Entry book;
    private boolean busy, syncing, moving, light, active;
    private int bg, ink, dim, field, size, gap;
    private String message="";
    private final Runnable send=()->sync(false);
    private final Runnable refresh=new Runnable() {
        public void run() { if (active) { sync(false); main.postDelayed(this,12000); } }
    };

    @Override protected void onCreate(Bundle saved) {
        super.onCreate(saved);
        prefs=getSharedPreferences("reader",MODE_PRIVATE);
        size=prefs.getInt("size",19);
        gap=prefs.getInt("gap",10);
        light=prefs.getBoolean("light",false);
        root=new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        setContentView(root);
        if (Build.VERSION.SDK_INT>=30) {
            getWindow().setDecorFitsSystemWindows(false);
            root.setOnApplyWindowInsetsListener((v,i)->{
                v.setPadding(i.getSystemWindowInsetLeft(),i.getSystemWindowInsetTop(),
                        i.getSystemWindowInsetRight(),i.getSystemWindowInsetBottom());
                return i;
            });
        }
        colors();
        try { library=new Library(this); }
        catch(Exception e) { notice("书架加载失败，已保留原始数据"); return; }
        try { library.resumeConnection(); }
        catch(Exception e) { notice("请重新配对服务器"); }
        shelf();
        if (saved!=null && library.books.containsKey(saved.getString("id")))
            open(library.books.get(saved.getString("id")));
    }

    private void colors() {
        bg=light?0xfffaf9f5:0xff151618;
        ink=light?0xff29292c:0xffd8d8dc;
        dim=light?0xff626269:0xffa0a1aa;
        field=light?0xffeae9e6:0xff242529;
        root.setBackgroundColor(bg);
        getWindow().setStatusBarColor(bg);
        getWindow().setNavigationBarColor(bg);
        getWindow().getDecorView().setSystemUiVisibility(light?
                View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR|View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR:0);
    }
    private int dp(int n) { return Math.round(n*getResources().getDisplayMetrics().density); }
    private LinearLayout row() {
        LinearLayout r=new LinearLayout(this);
        r.setGravity(Gravity.CENTER_VERTICAL);
        return r;
    }
    private TextView label(String s,int sp,int color) {
        TextView v=new TextView(this);
        v.setText(s); v.setTextSize(sp); v.setTextColor(color);
        return v;
    }
    private void fill(LinearLayout p, View v) {
        p.addView(v,p.getOrientation()==LinearLayout.HORIZONTAL ?
                new LinearLayout.LayoutParams(0,-2,1):new LinearLayout.LayoutParams(-1,0,1));
    }
    private GradientDrawable rounded(int color,int radius) {
        GradientDrawable d=new GradientDrawable();
        d.setColor(color); d.setCornerRadius(dp(radius)); return d;
    }
    private TextView action(String s,Runnable fn) {
        TextView v=label(s,15,ink);
        v.setGravity(Gravity.CENTER); v.setMinHeight(dp(48)); v.setMinWidth(dp(48));
        v.setPadding(dp(10),0,dp(10),0);
        v.setBackgroundResource(android.R.drawable.list_selector_background);
        v.setOnClickListener(x->fn.run()); v.setFocusable(true);
        return v;
    }
    private void notice(String s) { Toast.makeText(this,s,Toast.LENGTH_SHORT).show(); }
    private void state(String s) {
        message=s;
        if (status!=null) status.setText(s);
    }
    private AlertDialog.Builder dialog() {
        return new AlertDialog.Builder(this,light?android.R.style.Theme_Material_Light_Dialog_Alert:
                android.R.style.Theme_Material_Dialog_Alert);
    }

    private void shelf() {
        root.removeAllViews();
        LinearLayout bar=row();
        bar.setPadding(dp(20),dp(14),dp(8),0);
        TextView title=label("书架",27,ink);
        title.setTypeface(Typeface.DEFAULT_BOLD);
        fill(bar,title);
        bar.addView(action(light?"深色":"浅色",()->{toggle();shelf();}));
        bar.addView(action("同步",this::connection));
        bar.addView(action("＋ 导入",this::choose));
        root.addView(bar);
        status=label("",13,dim);
        status.setPadding(dp(21),dp(6),dp(18),dp(16));
        root.addView(status);
        List<Entry> entries=new ArrayList<>(library.books.values());
        entries.sort((a,b)->Long.compare(b.updated,a.updated));
        state(message.isEmpty()?(library.cloud==null?"本机阅读":"已配对 · "+library.cloud.address):message);
        if (entries.isEmpty()) {
            LinearLayout empty=new LinearLayout(this);
            empty.setOrientation(LinearLayout.VERTICAL); empty.setGravity(Gravity.CENTER);
            empty.addView(label("还没有书",21,ink));
            TextView hint=label("从手机导入 TXT、EPUB，或连接电脑的云书架",13,dim);
            hint.setPadding(dp(12),dp(12),dp(12),dp(22)); empty.addView(hint);
            TextView pick=action("选择书籍",this::choose); pick.setMinWidth(dp(124));
            pick.setBackground(rounded(field,10)); empty.addView(pick);
            empty.addView(action("连接服务器",this::connection)); fill(root,empty);
            return;
        }
        ListView books=new ListView(this);
        books.setDivider(null);
        books.setAdapter(new BaseAdapter(){
            public int getCount() {return entries.size();}
            public Entry getItem(int i) {return entries.get(i);}
            public long getItemId(int i) {return i;}
            public View getView(int i,View old,ViewGroup parent) {
                Entry e=getItem(i);
                LinearLayout item=row();
                item.setPadding(dp(20),dp(14),dp(14),dp(14));
                TextView mark=label(e.title.substring(0,e.title.offsetByCodePoints(0,1)),24,ink);
                mark.setGravity(Gravity.CENTER); mark.setBackground(rounded(field,6));
                item.addView(mark,dp(51),dp(70));
                LinearLayout info=new LinearLayout(MainActivity.this);
                info.setOrientation(LinearLayout.VERTICAL); info.setPadding(dp(16),0,dp(8),0);
                TextView name=label(e.title,17,ink);
                name.setSingleLine(); name.setEllipsize(TextUtils.TruncateAt.END);
                info.addView(name);
                String time=new SimpleDateFormat("MM-dd HH:mm",Locale.CHINA).format(new Date(e.updated));
                TextView summary=label(e.ext.toUpperCase(Locale.ROOT)+"   ·   "+e.percent()+"   ·   "+time,12,dim);
                summary.setPadding(0,dp(8),0,0); info.addView(summary);
                fill(item,info);
                item.addView(label(!library.file(e.id).isFile()?"下载":e.shared?"云端":library.cloud==null?"本机":"待上传",12,dim));
                return item;
            }
        });
        books.setOnItemClickListener((p,v,i,id)->open(entries.get(i)));
        books.setOnItemLongClickListener((p,v,i,id)->{menu(entries.get(i));return true;});
        fill(root,books);
        TextView help=label("长按书名可管理本机文件",12,dim);
        help.setGravity(Gravity.CENTER); help.setPadding(0,dp(10),0,dp(18)); root.addView(help);
    }

    private void menu(Entry e) {
        boolean here=library.file(e.id).isFile();
        if (!here) {open(e);return;}
        dialog().setTitle(e.title).setMessage("移除这本书在浮阅中的本机副本？原文件和云端书籍会保留。")
                .setNegativeButton("取消",null).setPositiveButton("移除",(a,b)->{
                    if (busy||syncing) {notice("请等待同步完成");return;}
                    if (library.file(e.id).delete()) {
                        if (!e.shared) library.books.remove(e.id);
                        save(); shelf();
                    } else notice("移除失败");
                }).show();
    }

    private void choose() {
        if (busy) return;
        Intent pick=new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("*/*");
        startActivityForResult(pick,7);
    }

    @Override protected void onActivityResult(int request,int result,Intent data) {
        super.onActivityResult(request,result,data);
        if (request!=7 || result!=RESULT_OK || data==null || data.getData()==null) return;
        Uri uri=data.getData();
        runTask("正在导入…",()->{
            String name="";
            try(Cursor c=getContentResolver().query(uri,new String[]{OpenableColumns.DISPLAY_NAME},null,null,null)) {
                if (c!=null && c.moveToFirst()) name=c.getString(0);
            }
            String ext=name.substring(name.lastIndexOf('.')+1).toLowerCase(Locale.ROOT);
            if (!ext.matches("txt|epub") || name.lastIndexOf('.')<=0) throw new IOException("请选择 TXT 或 EPUB 文件");
            File temp=File.createTempFile("import",".tmp",library.dir);
            try {
                try(InputStream in=getContentResolver().openInputStream(uri); OutputStream out=new FileOutputStream(temp)) {
                    if (in==null) throw new IOException("文件无法读取");
                    Cloud.copy(in,out,Document.MAX_FILE);
                }
                Document parsed=Document.load(temp,name.substring(0,name.lastIndexOf('.')),ext);
                String id=Document.id(temp);
                if (!library.file(id).isFile() && !temp.renameTo(library.file(id))) throw new IOException("保存失败");
                return new Entry(id,parsed.title,ext,parsed.text.length());
            } finally {temp.delete();}
        },e->{
            library.books.putIfAbsent(e.id,e);
            save(); shelf(); sync(false); open(library.books.get(e.id));
        });
    }

    private void open(Entry entry) {
        Cloud server=library.cloud;
        runTask("正在打开…",()->{
            File file=library.file(entry.id);
            if (!file.isFile()) {
                if (server==null) throw new IOException("请先配对服务器");
                server.download(entry.id,file);
            }
            return Document.load(file,entry.title,entry.ext);
        },parsed->{
            doc=parsed; book=library.books.get(entry.id);
            showReader();
        });
    }

    private void showReader() {
        root.removeAllViews();
        status=null;
        header=row();
        header.addView(action("‹ 书架",this::back));
        chapter=label("",14,dim); chapter.setSingleLine(); chapter.setEllipsize(TextUtils.TruncateAt.END);
        chapter.setGravity(Gravity.CENTER);
        chapter.setOnClickListener(v->contents());
        fill(header,chapter); header.addView(action("排版",this::settings));
        root.addView(header);
        list=new ListView(this);
        list.setDivider(null);
        list.setSelector(android.R.color.transparent);
        list.setPadding(dp(22),dp(12),dp(22),dp(12));
        list.setAdapter(new BaseAdapter(){
            public int getCount() {return doc.rows.size();}
            public String getItem(int i) {return doc.row(i);}
            public long getItemId(int i) {return i;}
            public View getView(int i,View old,ViewGroup parent) {
                TextView v=old==null?label("",size,ink):(TextView)old;
                v.setText(getItem(i)); v.setTextSize(size); v.setTextColor(ink);
                v.setLineSpacing(dp(gap),1); v.setIncludeFontPadding(false);
                v.setPadding(0,0,0,dp(gap)); return v;
            }
        });
        list.setOnItemClickListener((p,v,i,id)->{
            int visibility=header.getVisibility()==View.VISIBLE?View.GONE:View.VISIBLE;
            header.setVisibility(visibility); footer.setVisibility(visibility);
        });
        list.setOnScrollListener(new AbsListView.OnScrollListener(){
            public void onScrollStateChanged(AbsListView view,int s) {
                if (view!=list) return;
                if (s==SCROLL_STATE_TOUCH_SCROLL) moving=true;
                if (s==SCROLL_STATE_IDLE && moving) {capture();moving=false;save();}
            }
            public void onScroll(AbsListView v,int first,int count,int total) {
                if (moving && v==list) capture();
            }
        });
        fill(root,list);
        footer=new LinearLayout(this);footer.setOrientation(LinearLayout.VERTICAL);
        footer.setPadding(dp(10),0,dp(10),dp(4));
        seek=new SeekBar(this); seek.setMax(10000);
        seek.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener(){
            public void onStartTrackingTouch(SeekBar s) {}
            public void onProgressChanged(SeekBar s,int p,boolean user) {
                if (user) percent.setText(String.format(Locale.ROOT,"%.1f%%",p/100d));
            }
            public void onStopTrackingTouch(SeekBar s) {jump((int)((doc.text.length()-1L)*s.getProgress()/10000));}
        });
        footer.addView(seek);
        LinearLayout controls=row();
        controls.addView(action("目录",this::contents));
        controls.addView(action("上一章",()->change(-1)));
        percent=label("",13,dim); percent.setGravity(Gravity.CENTER); fill(controls,percent);
        controls.addView(action("下一章",()->change(1)));
        controls.addView(action(light?"夜间":"日间",()->{toggle();showReader();}));
        footer.addView(controls);root.addView(footer);
        locate(book.position(doc.text.length()));
    }

    private void capture() {
        if (book==null || list.getChildCount()==0) return;
        TextView v=(TextView)list.getChildAt(0);
        Layout layout=v.getLayout();
        if (layout==null) return;
        int line=layout.getLineForVertical(Math.max(0,list.getPaddingTop()-v.getTop()));
        int offset=doc.rows.get(list.getFirstVisiblePosition())+layout.getLineStart(line);
        boolean end=!list.canScrollVertically(1) && list.canScrollVertically(-1);
        if (book.offset!=offset || book.finished!=end) progress(offset,end);
    }

    private void progress(int pos,boolean end) {
        book.offset=pos;book.length=doc.text.length();book.finished=end;
        book.updated=System.currentTimeMillis();
        update(pos);
        if (active && library.cloud!=null) {main.removeCallbacks(send);main.postDelayed(send,1800);}
    }

    private void update(int pos) {
        chapter.setText(doc.chapters.get(Document.floor(doc.offsets,pos)));
        percent.setText(book.percent());
        seek.setProgress(book.finished?10000:(int)(pos*10000L/doc.text.length()));
    }

    private void locate(int pos) {
        moving=false;
        update(pos);
        int row=Document.floor(doc.rows,pos);
        ListView target=list;
        target.setSelectionFromTop(row,0);
        target.post(()->{
            if (list!=target || book==null || moving || target.getFirstVisiblePosition()!=row) return;
            TextView first=(TextView)target.getChildAt(0);
            if (first==null || first.getLayout()==null) return;
            Layout layout=first.getLayout();
            int line=layout.getLineForOffset(Math.min(first.length(),pos-doc.rows.get(row)));
            target.setSelectionFromTop(row,-layout.getLineTop(line));
        });
    }

    private void jump(int pos) {
        progress(pos,pos==doc.text.length()-1);
        locate(pos); save();
    }
    private void change(int delta) {
        int chapter=Document.floor(doc.offsets,book.position(doc.text.length()))+delta;
        if (chapter>=0 && chapter<doc.offsets.size()) jump(doc.offsets.get(chapter));
    }
    private void contents() {
        AlertDialog d=dialog().setTitle(book.title).setItems(doc.chapters.toArray(new String[0]),
            (a,i)->jump(doc.offsets.get(i))).create();
        d.show();
        d.getListView().setSelection(Document.floor(doc.offsets,book.position(doc.text.length())));
    }

    private void toggle() {
        light=!light;prefs.edit().putBoolean("light",light).apply();colors();
    }
    private void settings() {
        LinearLayout panel=new LinearLayout(this);
        panel.setOrientation(LinearLayout.VERTICAL);panel.setPadding(dp(24),dp(14),dp(24),0);
        slider(panel,"字号",14,36,size,n->size=n);
        slider(panel,"行距",0,25,gap,n->gap=n);
        dialog().setTitle("阅读排版").setView(panel).setPositiveButton("完成",null).show();
    }
    private void slider(LinearLayout parent,String name,int min,int max,int current,Consumer<Integer> apply) {
        TextView caption=label(name+"    "+current,15,ink);parent.addView(caption);
        SeekBar s=new SeekBar(this);s.setMax(max-min);s.setProgress(current-min);parent.addView(s,-1,dp(52));
        s.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener(){
            public void onStartTrackingTouch(SeekBar b) {}
            public void onProgressChanged(SeekBar b,int p,boolean user) {
                caption.setText(name+"    "+(p+min)); apply.accept(p+min);
                prefs.edit().putInt("size",size).putInt("gap",gap).apply();
                ((BaseAdapter)list.getAdapter()).notifyDataSetChanged();
                locate(book.position(doc.text.length()));
            }
            public void onStopTrackingTouch(SeekBar b) {}
        });
    }

    private void connection() {
        if (busy||syncing) {notice("正在处理，请稍候");return;}
        if (library.cloud!=null) {
            dialog().setTitle("云书架").setMessage(library.cloud.address+"\n已开启自动同步。新导入的书和阅读进度会自动上传，点书名可离线缓存。")
                .setPositiveButton("刷新",(d,i)->sync(true)).setNeutralButton("关闭",null)
                .setNegativeButton("断开连接",(d,i)->{
                    try {library.disconnect();state("已断开，已下载的书仍在本机");shelf();}
                    catch(Exception ex) {notice("保存失败");}
                }).show();
            return;
        }
        EditText code=new EditText(this);
        code.setHint("服务器配对码"); code.setSingleLine();
        code.setInputType(InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_VARIATION_PASSWORD);
        code.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        dialog().setTitle("连接云书架").setMessage("粘贴服务器 pair.txt 的完整内容。配对后将自动上传本机书架中的书籍、阅读记录及之后导入的书。")
            .setView(code).setNegativeButton("取消",null).setPositiveButton("连接",(d,i)->{
                String value=code.getText().toString().trim();
                runTask("正在配对…",()->{
                    Cloud server=new Cloud(value);
                    List<Entry> rows=server.exchange("[]");
                    library.connect(server,value);
                    return rows;
                },rows->{library.merge(rows); save();state("已连接");shelf();sync(false);});
            }).show();
    }

    private void sync(boolean manual) {
        if (library==null || library.cloud==null) return;
        if (syncing || busy) {
            if (active) {main.removeCallbacks(send);main.postDelayed(send,2000);}
            return;
        }
        final Cloud server=library.cloud;
        String payload;
        List<Entry> pending=new ArrayList<>();
        try {
            payload=library.payload(true);
            for (Entry e:library.books.values())
                if (!e.shared && library.file(e.id).isFile()) pending.add(new Entry(e.json()));
        } catch(Exception e){state("无法读取书架数据");return;}
        syncing=true;
        if (manual) state("正在同步…");
        worker.execute(()->{
            try {
                List<Entry> remote=server.exchange(payload);
                Set<String> known=new HashSet<>();
                for (Entry e:remote) known.add(e.id);
                JSONArray uploaded=new JSONArray();
                for (Entry e:pending) {
                    if (known.contains(e.id)) continue;
                    server.upload(library.file(e.id),e.id);
                    uploaded.put(e.json());
                    if (uploaded.length()>=5) break;
                }
                List<Entry> rows=uploaded.length()==0?remote:server.exchange(uploaded.toString());
                main.post(()->{
                    syncing=false;
                    if (isDestroyed() || library.cloud!=server) return;
                    boolean changed=library.merge(rows);
                    if (changed) save();
                    if (uploaded.length()>=5 && active) main.postDelayed(send,500);
                    if (book!=null && library.books.get(book.id)!=book) {
                        book=library.books.get(book.id);
                        locate(book.position(doc.text.length()));
                        if (active) notice("已接续另一台设备的进度");
                    }
                    state("已同步  "+new SimpleDateFormat("HH:mm",Locale.CHINA).format(new Date()));
                    if (changed && book==null && active && !busy) shelf();
                });
            } catch(Exception e) {
                main.post(()->{syncing=false;state("暂时无法同步，已保留本机进度");});
            }
        });
    }

    private <T> void runTask(String msg,Callable<T> task,Consumer<T> done) {
        if (busy) return;
        busy=true;state(msg);
        worker.execute(()->{
            try {
                T value=task.call();
                main.post(()->{busy=false;if(!isDestroyed()){state("");done.accept(value);}});
            } catch(Exception | OutOfMemoryError e) {
                main.post(()->{busy=false;state("操作失败，请检查文件或连接");
                    if (!isDestroyed()) notice(e instanceof IOException && e.getMessage()!=null ?
                        e.getMessage():"处理失败，请检查文件、配对码或可用内存");});
            }
        });
    }
    private void save() {
        try {library.save();} catch(Exception e) {notice("无法保存书架，请检查存储空间");}
    }
    private void back() {
        if (moving) capture();
        moving=false;save();book=null;doc=null;list=null;
        shelf();sync(false);
    }
    @Override public void onBackPressed() {
        if (book!=null) back(); else super.onBackPressed();
    }
    @Override protected void onSaveInstanceState(Bundle out) {
        if (book!=null) out.putString("id",book.id);
        super.onSaveInstanceState(out);
    }
    @Override protected void onResume() {super.onResume();active=true;main.post(refresh);}
    @Override protected void onPause() {
        active=false;main.removeCallbacks(refresh);main.removeCallbacks(send);
        if (book!=null) {if(moving)capture();moving=false;save();sync(false);}
        super.onPause();
    }
    @Override protected void onDestroy() {
        main.removeCallbacksAndMessages(null); worker.shutdown(); super.onDestroy();
    }
}
