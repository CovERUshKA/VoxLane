package io.voxlane.mic;

import android.Manifest;
import android.app.Dialog;
import android.app.StatusBarManager;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.content.res.ColorStateList;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.drawable.Icon;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.text.InputFilter;
import android.text.InputType;
import android.text.method.DigitsKeyListener;
import android.text.method.PasswordTransformationMethod;
import android.view.Gravity;
import android.view.View;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.Switch;
import android.widget.TextView;
import android.widget.Toast;
import java.util.function.IntConsumer;

public final class MainActivity extends Screen {
    private static final int CAMERA = 1, AUDIO = 2, NOTIFY = 3, SCAN = 4, BLUETOOTH = 5, LIVE_BT = 6;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final int[] rates = {48000, 24000, 16000};
    private final TextView[] choices = new TextView[3];
    private SharedPreferences prefs;
    private ScrollView scroll;
    private LinearLayout idle, live, manual, scanned, manualEntry, manualButton, returnAudio;
    private TextView badge, host, error, status, labelMic, liveInfo, sound, qualityHint;
    private TextView phoneMic, headsetMic, routeHint, receiving;
    private TextView livePhone, liveBluetooth, liveRouteHint;
    private AudioRoute.State lastRoute;
    private boolean lastDenoise;
    private ImageView mic;
    private EditText ip, pin;
    private Switch noise, listen, startMuted;
    private Meter meter, pcMeter;
    private UpdateUi updates;
    private TrustedPc trusted;
    private TextView pairTitle, trustedHint, remember, forget, tileAction;
    private LinearLayout savedButton, connectButton, changeButton;
    private boolean alternate;
    private Dialog optionsDialog;
    private int optionsTitle, reopenOptions;
    private static final int[] THEME_ICONS = {Glyph.CONTRAST, Glyph.SUN, Glyph.MOON};
    private int rate;
    private Pairing pair, pending;
    private boolean resumed, awaitingPermission, bluetooth, hadAudio;
    private int lastState = -1;
    private String lastError = "";
    private int lastStatus;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        prefs = getSharedPreferences("audio", MODE_PRIVATE);
        rate = prefs.getInt("rate", 48000);
        // Keep transient secrets in memory across rotation. Only an explicit save can persist a trusted QR.
        Form previous = (Form) getLastNonConfigurationInstance();
        trusted = previous == null ? new TrustedPc(this) : previous.trusted;
        if (previous != null) {
            pair = previous.pair;
            pending = previous.pending;
            awaitingPermission = previous.awaitingPermission;
            alternate = previous.alternate;
        }
        if (state != null) reopenOptions = state.getInt("options");
        scroll = new ScrollView(this);
        scroll.setVerticalScrollBarEnabled(false);
        scroll.setFillViewport(true);
        FrameLayout root = new FrameLayout(this);
        scroll.addView(root, FULL, AUTO);
        LinearLayout content = box(false);
        content.setFocusableInTouchMode(true);
        int pad = dp(16);
        content.setPadding(pad, dp(17), pad, dp(24));
        int width = Math.min(getResources().getDisplayMetrics().widthPixels, dp(530));
        root.addView(content, new FrameLayout.LayoutParams(width, AUTO, Gravity.TOP | Gravity.CENTER_HORIZONTAL));
        LinearLayout header = put(content, box(true), FULL, AUTO, 0);
        ImageView mark = put(header, new ImageView(this), dp(39), dp(39), 0);
        mark.setBackground(panel(0xff4744ed, 13, 0));
        mark.setImageDrawable(new Glyph(Glyph.LOGO, 0xffffffff, dp(25)));
        mark.setScaleType(ImageView.ScaleType.CENTER);
        LinearLayout brand = put(header, box(false), 0, AUTO, 9);
        TextView name = put(brand, label("VoxLane", 23, INK, true), FULL, dp(28), 0);
        name.setGravity(Gravity.CENTER_VERTICAL);
        name.setMaxLines(1);
        name.setAutoSizeTextTypeUniformWithConfiguration(13, 23, 1, android.util.TypedValue.COMPLEX_UNIT_SP);
        badge = put(header, center("", 12, SUB, true), AUTO, AUTO, 4);
        badge.setPadding(dp(8), dp(7), dp(8), dp(7));
        badge.setMaxWidth(dp(width < dp(350) ? 80 : 104));
        badge.setCompoundDrawablePadding(dp(4));
        String themeName = themeNames()[appearance];
        headerButton(header, THEME_ICONS[appearance], "", getString(R.string.theme) + " · " + themeName,
                v -> chooseTheme());
        String locale = I18n.label(this);
        boolean compact = width < dp(384) || getResources().getConfiguration().fontScale > 1.15f;
        headerButton(header, Glyph.GLOBE, compact ? "" : locale, getString(R.string.language) + " · " + locale,
                v -> I18n.choose(this));
        updates = new UpdateUi(this, prefs, brand, content, state);
        idle = put(content, box(false), FULL, AUTO, 17);
        live = put(content, box(false), FULL, AUTO, 17);
        buildIdle();
        buildLive();
        settingsRow(content, R.string.theme, themeName, v -> chooseTheme());
        updates.addSettingsRow(content);
        if (previous != null && previous.manual) {
            expandManual();
            ip.setText(previous.address);
            pin.setText(previous.code);
        }
        show(scroll);
        showPair();
        trusted.observe(this::trustChanged);
        update();
        if (previous != null && previous.live == MicService.running && previous.offset > 0) {
            int offset = previous.offset;
            scroll.post(() -> scroll.scrollTo(0, offset));
        }
    }

    private static final class Form {
        Pairing pair, pending;
        TrustedPc trusted;
        boolean manual, awaitingPermission, live, alternate;
        int offset;
        String address, code;
    }

    @Override public Object onRetainNonConfigurationInstance() {
        Form form = new Form();
        form.pair = pair;
        form.trusted = trusted;
        form.alternate = alternate;
        form.pending = pending;
        form.awaitingPermission = awaitingPermission;
        form.live = MicService.running;
        form.offset = scroll.getScrollY();
        form.manual = manualEntry.getVisibility() == View.VISIBLE;
        form.address = ip.getText().toString();
        form.code = pin.getText().toString();
        return form;
    }

    private void headerButton(LinearLayout parent, int icon, String text, String description,
                              View.OnClickListener tap) {
        LinearLayout button = put(parent, box(true), AUTO, dp(40), 6);
        button.setGravity(Gravity.CENTER);
        button.setMinimumWidth(dp(40));
        button.setPadding(dp(9), 0, dp(9), 0);
        button.setBackground(ripple(SURFACE, 14, 0));
        button.setContentDescription(description);
        button.setTooltipText(description);
        button.setFocusable(true);
        button.setOnClickListener(tap);
        ImageView symbol = put(button, new ImageView(this), dp(20), dp(20), 0);
        symbol.setImageDrawable(new Glyph(icon, BLUE, dp(20)));
        if (!text.isEmpty()) put(button, label(text, 12, BLUE, true), AUTO, AUTO, 4);
    }

    void settingsRow(LinearLayout parent, int title, String value, View.OnClickListener tap) {
        LinearLayout row = put(parent, box(true), FULL, AUTO, 14);
        row.setMinimumHeight(dp(56));
        row.setPadding(dp(18), dp(10), dp(18), dp(10));
        row.setBackground(ripple(SURFACE, 20, 0));
        row.setFocusable(true);
        row.setOnClickListener(tap);
        row.setContentDescription(getString(title) + " · " + value);
        put(row, label(getString(title), 16, INK, true), 0, AUTO, 0);
        TextView detail = put(row, label(value, 14, SUB, false), AUTO, AUTO, 8);
        detail.setMaxWidth(Math.min(dp(200), getResources().getDisplayMetrics().widthPixels * 2 / 5));
        detail.setGravity(Gravity.END);
        put(row, label("›", 24, BLUE, true), AUTO, AUTO, 12);
    }

    private String[] themeNames() {
        return new String[]{getString(R.string.theme_system), getString(R.string.theme_light),
                getString(R.string.theme_dark)};
    }

    private void chooseTheme() {
        showOptions(R.string.theme, themeNames(), THEME_ICONS, appearance, index -> {
            if (index == appearance) return;
            prefs.edit().putInt(APPEARANCE, index).apply();
            // MicService and any active update continue independently of this screen.
            recreate();
        });
    }

    void showOptions(int title, String[] choices, int[] icons, int selected, IntConsumer pick) {
        if (isFinishing() || isDestroyed() || optionsDialog != null) return;
        hideKeyboard();
        Dialog dialog = newSheet();
        optionsDialog = dialog;
        optionsTitle = title;
        LinearLayout body = sheetBody(dialog, title);
        for (int i = 0; i < choices.length; i++) {
            int index = i;
            boolean checked = selected == i;
            TextView choice = put(body, label(choices[i], 16, checked ? BLUE : INK, checked), FULL, AUTO, 4);
            choice.setGravity(Gravity.CENTER_VERTICAL);
            choice.setPadding(dp(14), dp(12), dp(14), dp(12));
            choice.setMinimumHeight(dp(50));
            choice.setBackground(ripple(checked ? PALE : SURFACE, 15, 0));
            choice.setCompoundDrawablePadding(dp(12));
            choice.setCompoundDrawablesWithIntrinsicBounds(
                    icons == null ? null : new Glyph(icons[i], checked ? BLUE : SUB, dp(21)),
                    null, checked ? new Glyph(Glyph.TICK, BLUE, dp(21)) : null, null);
            choice.setSelected(checked);
            choice.setFocusable(true);
            choice.setOnClickListener(v -> {
                dialog.dismiss();
                pick.accept(index);
            });
        }
        dialog.setOnDismissListener(d -> optionsDialog = null);
        showSheet(dialog);
    }

    private LinearLayout card(LinearLayout parent, int gap) {
        LinearLayout l = put(parent, box(false), FULL, AUTO, gap);
        l.setBackground(panel(SURFACE, 26, 0));
        l.setElevation(dp(1));
        int p = dp(18);
        l.setPadding(p, p, p, p);
        return l;
    }

    private ImageView studio(LinearLayout parent, boolean active) {
        int height = getResources().getConfiguration().screenWidthDp < 350 ? 130 : 161;
        if (active) height += 23;
        FrameLayout stage = put(parent, new FrameLayout(this), FULL, dp(height), 0);
        stage.addView(new View(this) {
            final Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
            final int halo = getColor(R.color.stage), ring = getColor(R.color.ring);
            final int medium = getColor(R.color.wave_medium), soft = getColor(R.color.wave_soft);
            final float[] bars = { .09f, .20f, .31f, .14f, .42f, .56f, .32f, .19f, .38f, .24f, .10f };
            @Override protected void onDraw(Canvas c) {
                float x = getWidth() / 2f, y = getHeight() / 2f;
                float r = y * .92f;
                paint.setStyle(Paint.Style.FILL);
                paint.setColor(halo);
                c.drawCircle(x,y,r,paint);
                paint.setStyle(Paint.Style.STROKE);
                paint.setStrokeWidth(dp(1));
                paint.setColor(ring);
                c.drawCircle(x,y,r * 1.07f,paint);
                paint.setStrokeCap(Paint.Cap.ROUND);
                float width = Math.max(0, x - .89f*r);
                float stride = width / (bars.length + 1);
                paint.setStrokeWidth(Math.min(dp(4), stride * .53f));
                for (int i = 0; i < bars.length; i++) {
                    float d = x - stride * (i + 1), h = r * bars[i] * .64f;
                    paint.setColor(i == 5 ? BLUE : i == 3 || i == 6 ? medium : soft);
                    c.drawLine(x-d,y-h,x-d,y+h,paint);
                    c.drawLine(x+d,y-h,x+d,y+h,paint);
                }
                paint.setColor(ORANGE);
                paint.setStrokeWidth(dp(3));
                c.save();
                c.translate(x + r * .96f,y - r * .68f);
                c.rotate(13);
                for (int i = 0; i < 4; i++) {
                    c.drawLine(-dp(8),0,dp(8),0,paint);
                    c.rotate(45);
                }
                c.restore();
                paint.setStyle(Paint.Style.FILL);
                c.drawCircle(x-r,y+r*.54f,dp(4),paint);
            }
        }, FULL, FULL);
        ImageView art = new ImageView(this);
        art.setScaleType(ImageView.ScaleType.FIT_CENTER);
        art.setImageResource(R.drawable.studio_mic);
        stage.addView(art, new FrameLayout.LayoutParams(dp(height), FULL, Gravity.CENTER));
        return art;
    }

    private void titleIcon(TextView field, int glyph) {
        field.setCompoundDrawablePadding(dp(9));
        field.setCompoundDrawablesWithIntrinsicBounds(new Glyph(glyph, BLUE, dp(21)), null, null, null);
    }

    private void buildIdle() {
        LinearLayout setup = card(idle, 0);
        studio(setup, false);
        manual = put(setup, box(false), FULL, AUTO, 12);
        put(manual, center(getString(R.string.pair_title), 23, INK, true), FULL, AUTO, 0);
        put(manual, center(getString(R.string.pair_hint), 14, SUB, false), FULL, AUTO, 8);
        put(manual, action(getString(R.string.scan), Glyph.QR, BLUE, ON_BLUE, v -> scan()), FULL, AUTO, 18);

        manualButton = put(manual, action(getString(R.string.manual), 0, PALE, BLUE,
                v -> expandManual()), FULL, AUTO, 10);
        manualEntry = put(manual, box(false), FULL, AUTO, 14);
        manualEntry.setVisibility(View.GONE);
        LinearLayout fields = put(manualEntry, box(true), FULL, AUTO, 0);
        LinearLayout left = put(fields, box(false), 0, AUTO, 0);
        ((LinearLayout.LayoutParams) left.getLayoutParams()).weight = 1.65f;
        LinearLayout right = put(fields, box(false), 0, AUTO, 10);
        ip = input(left, getString(R.string.ip), "192.168.0.2", false);
        ip.setText(prefs.getString("ip", ""));
        pin = input(right, getString(R.string.pin), "000000", true);
        pin.setTransformationMethod(PasswordTransformationMethod.getInstance());
        pin.setOnEditorActionListener((v, action, key) -> {
            if (action != EditorInfo.IME_ACTION_DONE) return false;
            manualStart();
            return true;
        });
        put(manualEntry, action(getString(R.string.connect), 0, BLUE, ON_BLUE, v -> manualStart()), FULL, AUTO, 13);
        savedButton = put(manual, action(getString(R.string.saved_pc), 0, SURFACE, BLUE, v -> {
            hideKeyboard();
            dismissError();
            pair = trusted.saved;
            showPair();
        }), FULL, AUTO, 10);
        scanned = put(setup, box(false), FULL, AUTO, 12);
        pairTitle = put(scanned, center(getString(R.string.qr_ok), 22, INK, true), FULL, AUTO, 0);
        host = put(scanned, center("", 16, SUB, false), FULL, AUTO, 8);
        trustedHint = put(scanned, center("", 14, SUB, false), FULL, AUTO, 8);
        remember = trustButton(scanned, BLUE, v -> {
            if (pair == null || !pair.trusted || trusted.busy || pending != null) return;
            dismissError();
            trusted.save(pair);
            showPair();
        });
        connectButton = put(scanned, action(getString(R.string.connect), Glyph.MIC, BLUE, ON_BLUE,
                v -> start(pair)), FULL, AUTO, 14);
        if (Build.VERSION.SDK_INT >= 33) {
            tileAction = trustButton(scanned, BLUE, v -> addTile());
            tileAction.setText(R.string.tile_add);
        } else tileAction = put(scanned, center(getString(R.string.tile_guide), 14, SUB, false), FULL, AUTO, 12);
        changeButton = put(scanned, action(getString(R.string.change_pc), 0, SURFACE, SUB, v -> {
            alternate = true;
            pair = null;
            dismissError();
            showPair();
        }), FULL, AUTO, 10);
        forget = trustButton(setup, RED, v -> confirmForget());
        forget.setText(R.string.forget_pc);
        error = put(setup, label("", 14, RED, false), FULL, AUTO, 13);
        error.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        error.setVisibility(View.GONE);

        LinearLayout options = card(idle, 14);
        listen = option(options, getString(R.string.system_audio), "listen", true, 0);
        titleIcon(listen, Glyph.PHONES);
        routeHint = put(options, label("", 13, SUB, false), FULL, AUTO, 0);
        listen.setOnCheckedChangeListener((v, on) -> {
            prefs.edit().putBoolean("listen", on).apply();
            setRouteHint();
        });
        setRouteHint();
        put(options, new View(this), FULL, dp(1), 14).setBackgroundColor(LINE);
        titleIcon(put(options, label(getString(R.string.microphone), 16, INK, true), FULL, AUTO, 15), Glyph.MIC);
        LinearLayout source = segmented(options);
        phoneMic = choice(source, getString(R.string.phone), v -> source(false));
        headsetMic = choice(source, "Bluetooth", v -> source(true));
        headsetMic.setEnabled(Build.VERSION.SDK_INT >= 31);
        if (!headsetMic.isEnabled()) headsetMic.setAlpha(.5f);
        TextView sourceNote = put(options, label("", 13, SUB, false), FULL, AUTO, 8);
        sourceNote.setText(Build.VERSION.SDK_INT >= 31
                ? getString(R.string.stereo_hint)
                : getString(R.string.bt_version));
        source(prefs.getBoolean("bluetooth", false) && Build.VERSION.SDK_INT >= 31);
        startMuted = option(options, getString(R.string.start_muted), "startMuted", false, 3);
        put(options, new View(this), FULL, dp(1), 7).setBackgroundColor(LINE);
        titleIcon(put(options, label(getString(R.string.quality), 16, INK, true), FULL, AUTO, 15), Glyph.WAVE);
        LinearLayout segmented = segmented(options);
        for (int i = 0; i < rates.length; i++) {
            final int choice = rates[i];
            choices[i] = choice(segmented, (choice / 1000) + " " + getString(R.string.khz), v -> {
                rate = choice;
                prefs.edit().putInt("rate", rate).apply();
                selectRate();
            });
        }
        qualityHint = put(options, label("", 13, SUB, false), FULL, AUTO, 10);
        selectRate();
        noise = option(options, getString(R.string.noise), "noise", true, 4);
        put(idle, center(getString(R.string.screen_off), 13, SUB, false), FULL, AUTO, 17);
    }

    private void expandManual() {
        alternate = true;
        manualButton.setVisibility(View.GONE);
        manualEntry.setVisibility(View.VISIBLE);
    }

    private void setRouteHint() {
        routeHint.setText(listen.isChecked()
                ? getString(R.string.speaker_warning)
                : getString(R.string.audio_off));
    }

    Switch option(LinearLayout parent, String title, String key, boolean initial, int gap) {
        Switch toggle = new Switch(this);
        toggle.setText(title);
        toggle.setTextColor(INK);
        toggle.setTextSize(16);
        toggle.setTypeface(android.graphics.Typeface.create("sans-serif-medium", 0));
        toggle.setMinHeight(dp(48));
        toggle.setSwitchPadding(dp(8));
        toggle.setChecked(prefs.getBoolean(key, initial));
        int[][] states = {{android.R.attr.state_checked}, {}};
        toggle.setThumbTintList(new ColorStateList(states, new int[] {BLUE, getColor(R.color.thumb)}));
        toggle.setTrackTintList(new ColorStateList(states, new int[] {getColor(R.color.track_checked), LINE}));
        toggle.setOnCheckedChangeListener((v, on) -> prefs.edit().putBoolean(key, on).apply());
        return put(parent, toggle, FULL, AUTO, gap);
    }

    private LinearLayout segmented(LinearLayout parent) {
        LinearLayout row = put(parent, box(true), FULL, AUTO, 11);
        row.setBackground(panel(PALE, 15, 0));
        row.setPadding(dp(4), dp(4), dp(4), dp(4));
        return row;
    }

    private TextView choice(LinearLayout parent, String title, View.OnClickListener tap) {
        TextView t = put(parent, center(title, 14, INK, true), 0, AUTO, 0);
        t.setMinimumHeight(dp(43));
        t.setFocusable(true);
        t.setOnClickListener(tap);
        return t;
    }

    private void select(TextView t, boolean on) {
        t.setSelected(on);
        t.setTextColor(on ? ON_BLUE : SUB);
        t.setBackground(ripple(on ? BLUE : PALE, 11, 0));
    }

    private void source(boolean bt) {
        bluetooth = bt;
        select(phoneMic, !bt);
        select(headsetMic, bt);
        prefs.edit().putBoolean("bluetooth", bt).apply();
    }

    private void switchLive(boolean bt) {
        if (!MicService.running || MicService.status == R.string.leaving) return;
        if (bt && Build.VERSION.SDK_INT >= 31 &&
                checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT) != PackageManager.PERMISSION_GRANTED) {
            requestPermissions(new String[]{Manifest.permission.BLUETOOTH_CONNECT}, LIVE_BT);
            return;
        }
        if (bt && bluetooth && (MicService.routeState == AudioRoute.State.HEADSET ||
                MicService.routeState == AudioRoute.State.SWITCHING)) return;
        if (MicService.chooseMicrophone(bt)) source(bt);
    }

    private void selectRate() {
        for (int i = 0; i < rates.length; i++) select(choices[i], rates[i] == rate);
        qualityHint.setText(rate == 48000 ? getString(R.string.high_quality)
                : rate == 24000 ? getString(R.string.medium_quality)
                : getString(R.string.low_quality));
    }

    private EditText input(LinearLayout parent, String name, String example, boolean code) {
        TextView title = put(parent, label(name, 13, SUB, true), FULL, AUTO, 0);
        EditText field = put(parent, new EditText(this), FULL, AUTO, 7);
        field.setId(View.generateViewId());
        title.setLabelFor(field.getId());
        field.setHint(example);
        field.setTextColor(INK);
        field.setHintTextColor(getColor(R.color.input_hint));
        field.setTextSize(15);
        field.setSingleLine(true);
        field.setSaveEnabled(false);
        field.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        field.setKeyListener(DigitsKeyListener.getInstance(code ? "0123456789" : "0123456789."));
        field.setRawInputType(InputType.TYPE_CLASS_NUMBER | (code ? 0 : InputType.TYPE_NUMBER_FLAG_DECIMAL));
        field.setFilters(new InputFilter[] { new InputFilter.LengthFilter(code ? 6 : 15) });
        field.setImeOptions((code ? EditorInfo.IME_ACTION_DONE : EditorInfo.IME_ACTION_NEXT)
                | EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING);
        field.setMinimumHeight(dp(49));
        field.setPadding(dp(10), dp(10), dp(8), dp(10));
        field.setBackground(panel(BG, 12, LINE));
        field.setOnFocusChangeListener((v, focused) -> {
            v.setBackground(panel(BG, 12, focused ? BLUE : LINE));
            if (focused && !MicService.running) dismissError();
        });
        return field;
    }

    private void buildLive() {
        LinearLayout top = card(live, 0);
        status = put(top, center("", 22, INK, true), FULL, AUTO, 2);
        liveInfo = put(top, center("", 14, SUB, false), FULL, AUTO, 8);
        mic = studio(top, true);
        mic.setFocusable(true);
        mic.setOnClickListener(v -> {
            if (MicService.connected) MicService.toggleMute();
            update();
        });
        meter = put(top, new Meter(this), FULL, dp(24), 12);
        if (Build.VERSION.SDK_INT >= 31) {
            LinearLayout sources = segmented(top);
            livePhone = choice(sources, getString(R.string.phone), v -> switchLive(false));
            liveBluetooth = choice(sources, "Bluetooth", v -> switchLive(true));
            livePhone.setContentDescription(getString(R.string.microphone) + " · " + getString(R.string.phone));
            liveBluetooth.setContentDescription(getString(R.string.microphone) + " · Bluetooth");
            liveRouteHint = put(top, center("", 13, SUB, false), FULL, AUTO, 8);
            liveRouteHint.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        }
        sound = put(top, center("", 13, SUB, false), FULL, AUTO, 8);
        labelMic = put(top, center("", 16, ON_BLUE, true), FULL, AUTO, 18);
        labelMic.setMinimumHeight(dp(52));
        labelMic.setPadding(dp(16), dp(10), dp(16), dp(10));
        labelMic.setCompoundDrawablePadding(dp(7));
        labelMic.setFocusable(true);
        labelMic.setOnClickListener(v -> mic.performClick());
        put(top, action(getString(R.string.disconnect), Glyph.STOP, getColor(R.color.error_surface), RED, v -> {
            MicService.stop(this);
            update();
        }), FULL, AUTO, 10);
        returnAudio = card(live, 14);
        titleIcon(put(returnAudio, label(getString(R.string.system_audio), 16, INK, true), FULL, AUTO, 0), Glyph.PHONES);
        pcMeter = put(returnAudio, new Meter(this), FULL, dp(22), 12);
        receiving = put(returnAudio, label("", 14, SUB, false), FULL, AUTO, 10);
        put(live, center(getString(R.string.select_input), 14, SUB, false), FULL, AUTO, 12);
    }

    private TextView trustButton(LinearLayout parent, int color, View.OnClickListener tap) {
        TextView button = put(parent, center("", 15, color, true), FULL, AUTO, 10);
        button.setMinimumHeight(dp(48));
        button.setPadding(dp(12), dp(10), dp(12), dp(10));
        button.setBackground(ripple(color == RED ? SURFACE : PALE, 16, 0));
        button.setFocusable(true);
        button.setOnClickListener(tap);
        return button;
    }

    private void trustChanged(TrustedPc.Event event) {
        switch (event) {
            case LOADED:
                if (!alternate && pair == null && pending == null) pair = trusted.saved;
                break;
            case SAVED:
                pair = trusted.saved;
                Toast.makeText(this, R.string.pc_saved, Toast.LENGTH_SHORT).show();
                break;
            case FORGOTTEN:
                if (pair != null && pair.trusted) pair = null;
                dismissError();
                Toast.makeText(this, R.string.pc_forgotten, Toast.LENGTH_SHORT).show();
                break;
            case READ_ERROR: showError(getString(R.string.pc_read_failed)); break;
            case WRITE_ERROR: showError(getString(R.string.pc_save_failed)); break;
            case DELETE_ERROR: showError(getString(R.string.pc_delete_failed)); break;
        }
        showPair();
    }

    private void addTile() {
        if (Build.VERSION.SDK_INT < 33 || trusted.saved == null || trusted.busy || !resumed) return;
        try {
            getSystemService(StatusBarManager.class).requestAddTileService(
                    new ComponentName(this, MicTile.class), getString(R.string.tile_label),
                    Icon.createWithResource(this, R.drawable.ic_tile), getMainExecutor(), result -> {
                        if (isFinishing() || isDestroyed()) return;
                        if (result == StatusBarManager.TILE_ADD_REQUEST_RESULT_TILE_ADDED ||
                                result == StatusBarManager.TILE_ADD_REQUEST_RESULT_TILE_ALREADY_ADDED)
                            Toast.makeText(this, R.string.tile_added, Toast.LENGTH_SHORT).show();
                        else if (result != StatusBarManager.TILE_ADD_REQUEST_RESULT_TILE_NOT_ADDED)
                            Toast.makeText(this, R.string.tile_guide, Toast.LENGTH_LONG).show();
                    });
        } catch (RuntimeException e) {
            Toast.makeText(this, R.string.tile_guide, Toast.LENGTH_LONG).show();
        }
    }

    private void confirmForget() {
        if (trusted.busy || pending != null || optionsDialog != null || MicService.running) return;
        hideKeyboard();
        Dialog dialog = newSheet();
        optionsDialog = dialog;
        optionsTitle = R.string.forget_pc;
        LinearLayout body = sheetBody(dialog, optionsTitle);
        put(body, label(getString(R.string.pc_forget_hint), 15, SUB, false), FULL, AUTO, 10);
        put(body, action(getString(R.string.forget_pc), 0, getColor(R.color.error_surface), RED, v -> {
            dialog.dismiss();
            trusted.forget();
            showPair();
        }), FULL, AUTO, 18);
        put(body, action(getString(R.string.update_cancel), 0, PALE, BLUE, v -> dialog.dismiss()), FULL, AUTO, 10);
        dialog.setOnDismissListener(d -> optionsDialog = null);
        showSheet(dialog);
    }

    private void showPair() {
        manual.setVisibility(pair == null ? View.VISIBLE : View.GONE);
        scanned.setVisibility(pair != null ? View.VISIBLE : View.GONE);
        boolean saved = pair != null && pair == trusted.saved;
        tileAction.setVisibility(saved ? View.VISIBLE : View.GONE);
        savedButton.setVisibility(trusted.saved != null ? View.VISIBLE : View.GONE);
        forget.setVisibility(saved || trusted.unreadable ? View.VISIBLE : View.GONE);
        forget.setEnabled(!trusted.busy);
        connectButton.setEnabled(!trusted.busy);
        changeButton.setEnabled(!trusted.busy);
        connectButton.setAlpha(trusted.busy ? .6f : 1f);
        remember.setVisibility(pair != null && pair.trusted && !saved ? View.VISIBLE : View.GONE);
        remember.setEnabled(!trusted.busy);
        remember.setText(trusted.busy ? R.string.pc_wait : trusted.saved != null || trusted.unreadable
                ? R.string.replace_pc : R.string.remember_pc);
        if (pair != null) {
            if (!pair.trusted) ip.setText(pair.ip);
            pairTitle.setText(saved ? R.string.saved_pc : R.string.qr_ok);
            host.setText(getString(R.string.pc) + "  ·  " + pair.ip);
            trustedHint.setVisibility(pair.trusted ? View.VISIBLE : View.GONE);
            trustedHint.setText(saved ? R.string.pc_saved_hint : R.string.pc_save_hint);
        }
    }

    private void manualStart() {
        String address = ip.getText().toString().trim();
        String code = pin.getText().toString().trim();
        if (!Pairing.local(address)) {
            ip.requestFocus();
            showError(getString(R.string.invalid_ip));
        } else if (!code.matches("[0-9]{6}")) {
            pin.requestFocus();
            showError(getString(R.string.invalid_pin));
        } else start(new Pairing(address, code, ""));
    }

    private void showError(String message) {
        error.setText(message);
        error.setVisibility(View.VISIBLE);
    }

    private void dismissError() {
        MicService.clearError();
        lastError = "";
        error.setVisibility(View.GONE);
    }

    void hideKeyboard() {
        ((InputMethodManager) getSystemService(INPUT_METHOD_SERVICE))
                .hideSoftInputFromWindow(scroll.getWindowToken(), 0);
        ip.clearFocus();
        pin.clearFocus();
    }

    private void scan() {
        alternate = true;
        dismissError();
        hideKeyboard();
        if (checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) {
            startActivityForResult(new Intent(this, ScannerActivity.class), SCAN);
        } else requestPermissions(new String[]{Manifest.permission.CAMERA}, CAMERA);
    }

    @Override protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        if (updates.onActivityResult(request, result)) return;
        if (request != SCAN) return;
        if (data == null) { expandManual(); return; }
        if (result != RESULT_OK) {
            expandManual();
            showError(getString(R.string.camera_error));
            return;
        }
        pair = Pairing.parse(data.getStringExtra("code"));
        if (pair == null) showError(getString(R.string.bad_qr));
        else {
            showPair();
            scroll.scrollTo(0, 0);
        }
    }

    private void start(Pairing p) {
        if (p == null || MicService.running || pending != null) return;
        dismissError();
        hideKeyboard();
        pending = p;
        continueStart();
    }

    private void continueStart() {
        if (pending == null || awaitingPermission || !resumed || isFinishing()) return;
        if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
            awaitingPermission = true;
            requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO}, AUDIO);
        } else if (bluetooth && Build.VERSION.SDK_INT >= 31
                && checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT) != PackageManager.PERMISSION_GRANTED) {
            awaitingPermission = true;
            requestPermissions(new String[]{Manifest.permission.BLUETOOTH_CONNECT}, BLUETOOTH);
        } else if (Build.VERSION.SDK_INT >= 33 && !prefs.getBoolean("askedNotify", false)
                && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) {
            awaitingPermission = true;
            prefs.edit().putBoolean("askedNotify", true).apply();
            requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS}, NOTIFY);
        } else {
            Pairing p = pending;
            pending = null;
            if (!p.trusted) prefs.edit().putString("ip", p.ip).apply();
            MicService.start(this, p, rate, noise.isChecked(),
                    listen.isChecked(), bluetooth, startMuted.isChecked());
            update();
        }
    }

    @Override public void onRequestPermissionsResult(int request, String[] permissions, int[] grants) {
        super.onRequestPermissionsResult(request, permissions, grants);
        boolean granted = grants.length > 0 && grants[0] == PackageManager.PERMISSION_GRANTED;
        if (request == LIVE_BT) {
            if (granted && checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT) == PackageManager.PERMISSION_GRANTED)
                switchLive(true);
            else Toast.makeText(this, R.string.devices_permission, Toast.LENGTH_LONG).show();
        } else if (request == CAMERA) {
            if (granted) scan();
            else {
                expandManual();
                showError(getString(R.string.camera_help));
            }
        } else if (request == AUDIO || request == NOTIFY || request == BLUETOOTH) {
            awaitingPermission = false;
            if (request == AUDIO && !granted) {
                pending = null;
                showError(getString(R.string.mic_permission));
            } else if (request == BLUETOOTH && !granted) {
                pending = null;
                showError(getString(R.string.devices_permission));
            } else continueStart();
        }
    }

    private final Runnable tick = new Runnable() {
        @Override public void run() {
            if (!resumed) return;
            update();
            ui.postDelayed(this, MicService.running ? 65 : 450);
        }
    };

    @Override protected void onResume() {
        super.onResume();
        resumed = true;
        continueStart();
        updates.resume();
        int options = reopenOptions;
        reopenOptions = 0;
        if (options == R.string.theme) chooseTheme();
        if (options == R.string.language) I18n.choose(this);
        if (options == R.string.forget_pc) confirmForget();
        tick.run();
    }

    @Override protected void onSaveInstanceState(Bundle state) {
        super.onSaveInstanceState(state);
        updates.save(state);
        if (optionsDialog != null && optionsDialog.isShowing()) state.putInt("options", optionsTitle);
    }

    @Override protected void onDestroy() {
        trusted.observe(null);
        if (optionsDialog != null) optionsDialog.dismiss();
        updates.destroy();
        super.onDestroy();
    }

    @Override protected void onPause() {
        resumed = false;
        ui.removeCallbacks(tick);
        super.onPause();
    }

    private void update() {
        if (resumed) updates.tick();
        int mode = !MicService.running ? 0 : !MicService.connected ? 1 : MicService.muted ? 2 : 3;
        boolean changed = mode != lastState;
        if (changed) {
            if (lastState <= 0 || mode == 0) scroll.scrollTo(0, 0);
            lastState = mode;
            idle.setVisibility(mode == 0 ? View.VISIBLE : View.GONE);
            live.setVisibility(mode == 0 ? View.GONE : View.VISIBLE);
            int accent = mode == 3 ? BLUE : ORANGE;
            badge.setText(new String[]{getString(R.string.waiting), getString(R.string.linking), getString(R.string.muted), getString(R.string.live)}[mode]);
            badge.setTextColor(mode == 3 ? BLUE : INK);
            badge.setBackground(panel(SURFACE, 20, 0));
            badge.setCompoundDrawablesWithIntrinsicBounds(new Glyph(Glyph.DOT, accent, dp(9)), null, null, null);
            if (mode > 0) {
                mic.setEnabled(mode != 1);
                mic.setAlpha(mode == 3 ? 1f : .52f);
                String action = mode == 3 ? getString(R.string.mute) : mode == 2 ? getString(R.string.unmute) : getString(R.string.connecting);
                mic.setContentDescription(action);
                labelMic.setEnabled(mode != 1);
                labelMic.setBackground(ripple(mode == 1 ? PALE : BLUE, 17, 0));
                labelMic.setTextColor(mode == 1 ? SUB : ON_BLUE);
                labelMic.setText(mode == 1 ? getString(R.string.wait_pc) : action);
                labelMic.setCompoundDrawablesWithIntrinsicBounds(mode == 1 ? null
                        : new Glyph(mode == 3 ? Glyph.MUTED : Glyph.MIC, ON_BLUE, dp(21)), null, null, null);
            }
        }
        if (mode == 0) {
            String failure = MicService.error;
            if (failure != null && !failure.isEmpty() && !failure.equals(lastError)) {
                lastError = failure;
                if (MicService.trustedSession && ("unreachable".equals(failure) || "lost".equals(failure)))
                    showError(getString(R.string.pc_unreachable));
                else if (MicService.trustedSession && ("changed_cert".equals(failure) || "denied".equals(failure)))
                    showError(getString(R.string.pc_rescan));
                else showError(getString(I18n.error(failure)));
            }
            return;
        }
        int message = MicService.status;
        AudioRoute.State route = MicService.routeState;
        if (changed || lastStatus != message || lastRoute != route || lastDenoise != MicService.denoiseEnabled) {
            lastStatus = message;
            lastRoute = route;
            lastDenoise = MicService.denoiseEnabled;
            boolean bt = route == AudioRoute.State.HEADSET;
            boolean switching = route == AudioRoute.State.SWITCHING;
            if (livePhone != null) {
                select(livePhone, !bt && !switching);
                select(liveBluetooth, bt || switching);
                int hint = switching && mode == 2 ? R.string.bt_switching : route == AudioRoute.State.WAITING
                        ? R.string.bt_waiting : route == AudioRoute.State.FAILED
                        ? R.string.bt_failed : route == AudioRoute.State.CALL ? R.string.finish_call : 0;
                liveRouteHint.setVisibility(hint == 0 ? View.GONE : View.VISIBLE);
                if (hint != 0) liveRouteHint.setText(hint);
            }
            status.setText(lastStatus);
            liveInfo.setText(getString(R.string.pc) + "  ·  " + MicService.host);
            int hz = MicService.sampleRate;
            sound.setVisibility(mode == 1 || switching ? View.GONE : View.VISIBLE);
            sound.setText(getString(R.string.microphone) + " · " + (bt ? "Bluetooth" : getString(R.string.phone)) + "  ·  "
                    + java.text.NumberFormat.getNumberInstance(getResources().getConfiguration().getLocales().get(0)).format(hz / 1000.0) + " " + getString(R.string.khz)
                    + (MicService.denoiseEnabled ? "  ·  " + getString(R.string.noise) : ""));
        }
        meter.setPeak(mode == 3 ? MicService.peak : 0);
        boolean listenOn = mode > 1 && MicService.listening;
        returnAudio.setVisibility(listenOn ? View.VISIBLE : View.GONE);
        if (listenOn) {
            boolean receivingNow = MicService.hasPcAudio();
            if (changed || hadAudio != receivingNow || receiving.length() == 0) {
                hadAudio = receivingNow;
                receiving.setText(receivingNow ? getString(R.string.receiving)
                        : getString(R.string.enable_pc));
            }
            pcMeter.setPeak(receivingNow ? MicService.pcPeak : 0);
        }
    }

    private final class Meter extends View {
        final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
        float level;
        Meter(Context context) { super(context); }
        void setPeak(float value) {
            float next = Math.max(value > 0 ? (float) Math.pow(Math.min(1, value), 0.4) : 0, level * .78f);
            if (next < .02f) next = 0;
            if (next != level) { level = next; invalidate(); }
        }
        @Override protected void onDraw(Canvas canvas) {
            int count = 32;
            float unit = (float) getWidth() / count;
            for (int i = 0; i < count; i++) {
                float height = getHeight() * (.35f + .65f * i/(count-1));
                float y = (getHeight() - height)/2;
                p.setColor(i < level * count ? (i > 28 ? RED : i > 24 ? ORANGE : BLUE) : LINE);
                canvas.drawRoundRect((i + .16f)*unit, y, (i + .84f)*unit, y + height, unit/3, unit/3, p);
            }
        }
    }
}
