package com.floatread.reader;

import org.json.JSONObject;
import org.json.JSONException;
import java.util.Locale;

final class Entry {
    final String id, title, ext;
    int length, offset;
    long updated;
    boolean finished;
    boolean shared;

    Entry(String id,String title,String ext,int length) {
        this.id=id;
        String clean=title.replaceAll("\\p{Cc}"," ").trim();
        this.title=clean.isEmpty()?"未命名":clean.substring(0,Math.min(256,clean.length()));
        this.ext=ext;
        this.length=length;
        this.updated=System.currentTimeMillis();
    }

    Entry(JSONObject j) throws JSONException {
        id=j.getString("id");
        title=j.getString("title");
        ext=j.getString("ext");
        offset=j.getInt("offset");
        length=j.getInt("length");
        updated=j.getLong("updated");
        finished=j.getBoolean("finished");
        shared=j.optBoolean("shared",true);
        if (!id.matches("[a-f0-9]{64}") || !ext.matches("txt|epub") ||
                title.isEmpty() || title.length()>256 || offset<0 || length<=0 || offset>length ||
                updated<=0)
            throw new JSONException("书架数据或设备时间异常");
    }

    JSONObject json() throws JSONException {
        return new JSONObject().put("id",id).put("title",title).put("ext",ext)
            .put("offset",offset).put("length",length).put("updated",updated).put("finished",finished);
    }

    int position(int size) { return finished ? size-1 : (int)Math.min(size-1,(long)offset*size/length); }
    String percent() { return String.format(Locale.ROOT,"%.1f%%",finished?100:100d*offset/length); }
}
