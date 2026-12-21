package com.catquest.account;

import android.app.Activity;
import android.content.Context;
import android.os.CancellationSignal;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;
import androidx.annotation.Keep;
import androidx.credentials.CredentialManager;
import androidx.credentials.CredentialManagerCallback;
import androidx.credentials.GetCredentialRequest;
import androidx.credentials.GetCredentialResponse;
import androidx.credentials.exceptions.GetCredentialCancellationException;
import androidx.credentials.exceptions.GetCredentialException;
import com.google.android.libraries.identity.googleid.GetSignInWithGoogleOption;
import com.google.android.libraries.identity.googleid.GoogleIdTokenCredential;
import com.unity3d.player.UnityPlayer;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.util.Arrays;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

@Keep
public final class GoogleAccount {
    private GoogleAccount() {}
    private static CancellationSignal current;
    private static String request;

    public static synchronized void cancel(String id) {
        if (!id.equals(request)) return;
        CancellationSignal active = current;
        current = null;
        request = null;
        if (active != null) active.cancel();
    }

    private static synchronized void finish(String receiver, String id, String response) {
        if (!id.equals(request)) return;
        request = null;
        current = null;
        UnityPlayer.UnitySendMessage(receiver, "OnGoogleSignIn", id + "|" + response);
    }

    public static synchronized void signIn(Activity activity, String receiver, String id,
                                            String webClientId, String nonce) {
        if (current != null) cancel(request);
        CancellationSignal signal = new CancellationSignal();
        request = id;
        current = signal;
        activity.runOnUiThread(() -> {
            if (signal.isCanceled()) return;
            try {
                GetSignInWithGoogleOption option = new GetSignInWithGoogleOption.Builder(webClientId)
                    .setNonce(nonce).build();
                GetCredentialRequest input = new GetCredentialRequest.Builder()
                    .addCredentialOption(option).build();
                CredentialManager.create(activity).getCredentialAsync(
                    activity, input, signal, activity::runOnUiThread,
                    new CredentialManagerCallback<GetCredentialResponse, GetCredentialException>() {
                        @Override public void onResult(GetCredentialResponse result) {
                            try {
                                String token = GoogleIdTokenCredential.createFrom(
                                    result.getCredential().getData()).getIdToken();
                                finish(receiver, id, token);
                            } catch (Exception invalid) { finish(receiver, id, "invalid"); }
                        }
                        @Override public void onError(GetCredentialException error) {
                            finish(receiver, id, error instanceof GetCredentialCancellationException
                                ? "cancel" : "failed");
                        }
                    });
            } catch (RuntimeException unavailable) { finish(receiver, id, "unavailable"); }
        });
    }

    private static final String STORE = "AndroidKeyStore";
    private static final String PREFS = "cq.secure.session";
    private static final String ALGORITHM = "AES/GCM/NoPadding";

    private static SecretKey key(String alias, boolean create) throws Exception {
        KeyStore store = KeyStore.getInstance(STORE);
        store.load(null);
        SecretKey existing = (SecretKey) store.getKey(alias, null);
        if (existing != null || !create) return existing;
        KeyGenerator generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, STORE);
        generator.init(new KeyGenParameterSpec.Builder(alias,
            KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
            .setKeySize(256).setBlockModes(KeyProperties.BLOCK_MODE_GCM)
            .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build());
        return generator.generateKey();
    }

    // Preferences hold only authenticated ciphertext and a fresh OS-generated IV.
    public static boolean save(Context context, String target, String data) {
        try {
            Cipher cipher = Cipher.getInstance(ALGORITHM);
            cipher.init(Cipher.ENCRYPT_MODE, key(target, true));
            byte[] nonce = cipher.getIV();
            if (nonce.length != 12) return false;
            byte[] encrypted = cipher.doFinal(data.getBytes(StandardCharsets.UTF_8));
            byte[] bytes = Arrays.copyOf(nonce, nonce.length + encrypted.length);
            System.arraycopy(encrypted, 0, bytes, nonce.length, encrypted.length);
            return context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit()
                .putString(target, Base64.encodeToString(bytes, Base64.NO_WRAP)).commit();
        } catch (Exception unavailable) { return false; }
    }

    public static String load(Context context, String target) {
        try {
            String item = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getString(target, null);
            if (item == null || item.length() > 32768) return null;
            byte[] bytes = Base64.decode(item, Base64.NO_WRAP);
            if (bytes.length < 28) return null;
            Cipher cipher = Cipher.getInstance(ALGORITHM);
            cipher.init(Cipher.DECRYPT_MODE, key(target, false), new GCMParameterSpec(128, bytes, 0, 12));
            return new String(cipher.doFinal(bytes, 12, bytes.length - 12), StandardCharsets.UTF_8);
        } catch (Exception unavailable) { return null; }
    }

    public static boolean forget(Context context, String target) {
        boolean removed = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit().remove(target).commit();
        try {
            KeyStore store = KeyStore.getInstance(STORE);
            store.load(null);
            store.deleteEntry(target);
            return true;
        } catch (Exception unavailable) { return removed; }
    }
}
