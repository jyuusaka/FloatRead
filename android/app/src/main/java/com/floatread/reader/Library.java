package com.floatread.reader;

import android.content.Context;
import java.nio.file.Files;
import java.nio.file.StandardCopyOption;
import android.security.keystore.KeyProperties;
import android.security.keystore.KeyGenParameterSpec;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.util.*;
import javax.crypto.*;
import javax.crypto.spec.GCMParameterSpec;
import org.json.*;

final class Library {
    final Map<String,Entry> books = new HashMap<>();
    final File dir;
    final File records;
    private final File pair;
    private static final String KEY="FloatReadPair";
    Cloud cloud;

    Library(Context context) throws Exception {
        dir=context.getFilesDir();
        records=new File(dir,"shelf.json");
        pair=new File(dir,"server.bin");
        if (records.exists()) {
            JSONArray rows=new JSONArray(new String(Files.readAllBytes(records.toPath()),StandardCharsets.UTF_8));
            for (int i=0;i<rows.length();i++) {
                Entry row=new Entry(rows.getJSONObject(i));
                books.put(row.id,row);
            }
        }
    }

    File file(String id) { return new File(dir,id+".book"); }

    private void write(File file,byte[] bytes) throws IOException {
        File temp=File.createTempFile("save-",".tmp",dir);
        try {
            try (FileOutputStream out=new FileOutputStream(temp)) {
                out.write(bytes);
                out.getFD().sync();
            }
            Files.move(temp.toPath(),file.toPath(),StandardCopyOption.ATOMIC_MOVE,StandardCopyOption.REPLACE_EXISTING);
        } finally { temp.delete(); }
    }

    String payload(boolean sharedOnly) throws JSONException {
        JSONArray data=new JSONArray();
        for (Entry row:books.values()) {
            if (!sharedOnly) data.put(row.json().put("shared",row.shared));
            else if (row.shared) data.put(row.json());
        }
        return data.toString();
    }

    void save() throws Exception { write(records,payload(false).getBytes(StandardCharsets.UTF_8)); }

    boolean merge(List<Entry> rows) {
        boolean changed=false;
        for (Entry row:rows) {
            Entry old=books.get(row.id);
            if (old==null || (!old.shared && old.offset==0 && !old.finished) || row.updated>old.updated) {
                books.put(row.id,row);
                changed=true;
            } else if (!old.shared) {
                old.shared=true;
                changed=true;
            }
        }
        return changed;
    }

    private SecretKey key() throws Exception {
        KeyStore store=KeyStore.getInstance("AndroidKeyStore");
        store.load(null);
        if (store.containsAlias(KEY)) return (SecretKey)store.getKey(KEY,null);
        KeyGenerator gen=KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES,"AndroidKeyStore");
        gen.init(new KeyGenParameterSpec.Builder(KEY,KeyProperties.PURPOSE_ENCRYPT|KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build());
        return gen.generateKey();
    }

    void connect(Cloud server,String code) throws Exception {
        Cipher cipher=Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.ENCRYPT_MODE,key());
        ByteArrayOutputStream b=new ByteArrayOutputStream();
        b.write(cipher.getIV());
        b.write(cipher.doFinal(code.getBytes(StandardCharsets.UTF_8)));
        write(pair,b.toByteArray());
        cloud=server;
    }

    void resumeConnection() throws Exception {
        if (!pair.exists()) return;
        byte[] b=Files.readAllBytes(pair.toPath());
        Cipher cipher=Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.DECRYPT_MODE,key(),new GCMParameterSpec(128,b,0,12));
        cloud=new Cloud(new String(cipher.doFinal(b,12,b.length-12),StandardCharsets.UTF_8));
    }

    void disconnect() throws Exception {
        Files.deleteIfExists(pair.toPath());
        cloud=null;
        for (Entry e:new ArrayList<>(books.values())) {
            if (!file(e.id).isFile()) books.remove(e.id);
            else e.shared=false;
        }
        save();
    }
}
