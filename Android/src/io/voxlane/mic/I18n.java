package io.voxlane.mic;

import android.app.Activity;
import android.app.AlertDialog;
import android.app.LocaleManager;
import android.content.Context;
import android.content.SharedPreferences;
import android.content.res.Configuration;
import android.content.res.Resources;
import android.os.Build;
import android.os.LocaleList;
import java.util.Locale;

/** Android 13+ persists the app locale in Settings. Earlier versions use a private preference. */
final class I18n {
    static final String KEY = "language";
    private static final String[] TAGS = {
        "", "en", "ru", "de", "es", "fr", "pt-BR", "uk", "ja", "ko", "zh-CN"
    };

    static SharedPreferences preferences(Context c) {
        return c.getSharedPreferences("audio", Context.MODE_PRIVATE);
    }

    static Context localized(Context base) {
        if (Build.VERSION.SDK_INT >= 33) return base;
        String tag = preferences(base).getString(KEY, "");
        if (tag.isEmpty()) return base;
        Configuration override = new Configuration(base.getResources().getConfiguration());
        override.setLocale(Locale.forLanguageTag(tag));
        return base.createConfigurationContext(override);
    }

    static Resources strings(Context context) {
        return localized(context).getResources();
    }

    static String label(Context context) {
        LocaleList system = context.getResources().getConfiguration().getLocales();
        for (int i = 0; i < system.size(); i++) {
            String code = system.get(i).getLanguage();
            for (String tag : TAGS)
                if (!tag.isEmpty() && tag.startsWith(code) && code.length() == 2)
                    return code.toUpperCase(Locale.ROOT);
        }
        return "EN";
    }

    static void choose(Activity activity) {
        String current;
        if (Build.VERSION.SDK_INT >= 33) {
            LocaleList locales = activity.getSystemService(LocaleManager.class).getApplicationLocales();
            current = locales.isEmpty() ? "" : locales.get(0).toLanguageTag();
        } else current = preferences(activity).getString(KEY, "");
        String[] names = {activity.getString(R.string.automatic), "English", "Русский", "Deutsch",
                "Español", "Français", "Português (Brasil)", "Українська", "日本語", "한국어", "简体中文"};
        int selected = 0;
        for (int i = 1; i < TAGS.length; i++) {
            if (TAGS[i].equalsIgnoreCase(current)) selected = i;
        }
        final int was = selected;
        new AlertDialog.Builder(activity)
                .setTitle(R.string.language)
                .setSingleChoiceItems(names, selected, (dialog, index) -> {
                    dialog.dismiss();
                    if (index == was) return;
                    String tag = TAGS[index];
                    if (Build.VERSION.SDK_INT >= 33) {
                        activity.getSystemService(LocaleManager.class)
                                .setApplicationLocales(LocaleList.forLanguageTags(tag));
                    } else {
                        preferences(activity).edit().putString(KEY, tag).apply();
                        activity.recreate();
                    }
                })
                .setNegativeButton(android.R.string.cancel, null)
                .show();
    }

    // Transport remains plain Java for the desktop interoperability tests.
    // Resolve errors only when displayed, including after a language change.
    static int error(String key) {
        switch (key) {
            case "bad_rate": return R.string.bad_rate;
            case "bt_failed": return R.string.bt_failed;
            case "bt_required": return R.string.bt_required;
            case "bt_version": return R.string.bt_version;
            case "changed_cert": return R.string.changed_cert;
            case "check_version": return R.string.check_version;
            case "connect_headset": return R.string.connect_headset;
            case "denied": return R.string.denied;
            case "disconnected": return R.string.disconnected;
            case "finish_call": return R.string.finish_call;
            case "invalid_ip": return R.string.invalid_ip;
            case "invalid_pin": return R.string.invalid_pin;
            case "lost": return R.string.lost;
            case "mic_busy": return R.string.mic_busy;
            case "mic_failed": return R.string.mic_failed;
            case "mic_permission": return R.string.mic_permission;
            case "mic_unavailable": return R.string.mic_unavailable;
            case "output_rate": return R.string.output_rate;
            case "pc_busy": return R.string.pc_busy;
            case "playback_failed": return R.string.playback_failed;
            case "playback_lost": return R.string.playback_lost;
            case "rescan": return R.string.rescan;
            case "start_failed": return R.string.start_failed;
            case "start_help": return R.string.start_help;
            case "tls_failed": return R.string.tls_failed;
            case "unplugged": return R.string.unplugged;
            case "unreachable": return R.string.unreachable;
            case "use_phone": return R.string.use_phone;
            default: return R.string.start_failed;
        }
    }
}
