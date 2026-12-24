package com.vrviewer.advanced;

import android.app.Activity;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.provider.DocumentsContract;
import com.unity3d.player.UnityPlayer;

/**
 * Shows Android's own folder picker and sends the chosen folder's file path to Unity.
 * Unity's activity cannot receive activity results, so this small transparent activity does.
 */
public class FolderPickerActivity extends Activity {
    private static final int REQUEST = 4711;
    private String receiver;

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        receiver = getIntent().getStringExtra("receiver");
        if (state != null) return;   // recreated while the picker was open: its result is still on the way
        try {
            startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT_TREE), REQUEST);
        } catch (Exception e) {
            send("");
        }
    }

    @Override
    protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        String path = "";
        if (request == REQUEST && result == RESULT_OK && data != null && data.getData() != null) {
            path = toPath(data.getData());
        }
        send(path);
    }

    /** "primary:Movies" -> /storage/emulated/0/Movies, "1234-ABCD:Videos" -> /storage/1234-ABCD/Videos. */
    private static String toPath(Uri tree) {
        String id = DocumentsContract.getTreeDocumentId(tree);
        int colon = id.indexOf(':');
        String volume = colon < 0 ? id : id.substring(0, colon);
        String relative = colon < 0 ? "" : id.substring(colon + 1);
        String root = volume.equals("primary") ? "/storage/emulated/0" : "/storage/" + volume;
        return relative.isEmpty() ? root : root + "/" + relative;
    }

    private void send(String path) {
        if (receiver != null) UnityPlayer.UnitySendMessage(receiver, "OnFolderPicked", path);
        finish();
    }
}
