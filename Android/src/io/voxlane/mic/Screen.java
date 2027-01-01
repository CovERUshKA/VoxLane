package io.voxlane.mic;

import android.app.Activity;
import android.app.Dialog;
import android.content.res.ColorStateList;
import android.content.res.Configuration;
import android.graphics.Canvas;
import android.graphics.ColorFilter;
import android.graphics.Paint;
import android.graphics.PixelFormat;
import android.graphics.Typeface;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.os.Build;
import android.os.Bundle;
import android.view.Gravity;
import android.view.View;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

abstract class Screen extends Activity {
    static final String APPEARANCE = "appearance";
    static final int SYSTEM = 0, LIGHT = 1, DARK = 2;
    int appearance;
    boolean dark;
    // Per-activity colors. A previous activity can still be drawing during recreation.
    int BG, SURFACE, LINE, INK, SUB, BLUE, ON_BLUE, ORANGE, PALE, RED;
    static final int FULL = -1, AUTO = -2;

    @Override protected void attachBaseContext(android.content.Context base) {
        int setting = I18n.preferences(base).getInt(APPEARANCE, SYSTEM);
        appearance = setting == LIGHT || setting == DARK ? setting : SYSTEM;
        int night = appearance == DARK ? Configuration.UI_MODE_NIGHT_YES :
                appearance == LIGHT ? Configuration.UI_MODE_NIGHT_NO : Configuration.UI_MODE_NIGHT_UNDEFINED;
        super.attachBaseContext(I18n.localized(base, night));
    }

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        dark = (getResources().getConfiguration().uiMode & Configuration.UI_MODE_NIGHT_MASK)
                == Configuration.UI_MODE_NIGHT_YES;
        BG = getColor(R.color.background);
        SURFACE = getColor(R.color.surface);
        LINE = getColor(R.color.line);
        INK = getColor(R.color.ink);
        SUB = getColor(R.color.secondary);
        BLUE = getColor(R.color.accent);
        ON_BLUE = getColor(R.color.on_accent);
        ORANGE = getColor(R.color.orange);
        PALE = getColor(R.color.tint);
        RED = getColor(R.color.error);
    }

    int dp(float d) { return Math.round(d * getResources().getDisplayMetrics().density); }

    @SuppressWarnings("deprecation")
    void show(View root) {
        root.setBackgroundColor(BG);
        if (Build.VERSION.SDK_INT >= 29) getWindow().setNavigationBarContrastEnforced(false);
        if (Build.VERSION.SDK_INT >= 30) {
            getWindow().setDecorFitsSystemWindows(false);
            int light = WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS
                    | WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS;
            WindowInsetsController controller = getWindow().getInsetsController();
            if (controller != null) controller.setSystemBarsAppearance(dark ? 0 : light, light);
            root.setOnApplyWindowInsetsListener((v, wi) -> {
                android.graphics.Insets in = wi.getInsets(WindowInsets.Type.systemBars()
                        | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime());
                v.setPadding(in.left, in.top, in.right, in.bottom);
                return wi;
            });
        } else {
            int light = View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR | View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR;
            getWindow().getDecorView().setSystemUiVisibility(dark ? 0 : light);
        }
        setContentView(root);
    }

    LinearLayout box(boolean horizontal) {
        LinearLayout l = new LinearLayout(this);
        l.setOrientation(horizontal ? LinearLayout.HORIZONTAL : LinearLayout.VERTICAL);
        l.setGravity(horizontal ? Gravity.CENTER_VERTICAL : Gravity.CENTER_HORIZONTAL);
        return l;
    }

    <T extends View> T put(LinearLayout parent, T child, int width, int height, int gap) {
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(width, height);
        if (width == 0 || height == 0) params.weight = 1f;
        if (parent.getOrientation() == LinearLayout.HORIZONTAL) params.leftMargin = dp(gap);
        else params.topMargin = dp(gap);
        parent.addView(child, params);
        return child;
    }

    TextView label(String value, int size, int color, boolean medium) {
        TextView t = new TextView(this);
        t.setText(value);
        t.setTextColor(color);
        t.setTextSize(size);
        t.setTypeface(Typeface.create(medium ? "sans-serif-medium" : "sans-serif",
                medium && size >= 20 ? Typeface.BOLD : Typeface.NORMAL));
        if (medium && size >= 20) t.setLetterSpacing(-.024f);
        t.setIncludeFontPadding(false);
        t.setLineSpacing(0, 1.15f);
        return t;
    }

    TextView center(String value, int size, int color, boolean medium) {
        TextView t = label(value, size, color, medium);
        t.setGravity(Gravity.CENTER);
        return t;
    }

    GradientDrawable panel(int color, int radius, int stroke) {
        GradientDrawable d = new GradientDrawable();
        d.setCornerRadius(dp(radius));
        d.setColor(color);
        if (stroke != 0) d.setStroke(dp(1), stroke);
        return d;
    }

    Drawable ripple(int bg, int radius, int stroke) {
        return new RippleDrawable(ColorStateList.valueOf(getColor(bg == BLUE ? R.color.ripple_primary : R.color.ripple)),
                panel(bg, radius, stroke), panel(INK, radius, 0));
    }

    Dialog newSheet() {
        return new Dialog(this, dark ? android.R.style.Theme_Material_Dialog_NoActionBar
                : android.R.style.Theme_Material_Light_Dialog_NoActionBar);
    }

    LinearLayout sheetBody(Dialog sheet, int title) {
        ScrollView scroll = new ScrollView(this);
        LinearLayout body = box(false);
        scroll.addView(body, FULL, AUTO);
        body.setPadding(dp(20), dp(12), dp(20), dp(12));
        LinearLayout top = put(body, box(true), FULL, AUTO, 0);
        put(top, label(getString(title), 22, INK, true), 0, AUTO, 0);
        TextView close = put(top, center("×", 24, SUB, false), dp(46), dp(46), 4);
        close.setBackground(ripple(SURFACE, 23, 0));
        close.setFocusable(true);
        close.setContentDescription(getString(R.string.update_close));
        close.setOnClickListener(v -> sheet.dismiss());
        sheet.setContentView(scroll);
        sheet.getWindow().setBackgroundDrawable(panel(SURFACE, 26, 0));
        sheet.setCanceledOnTouchOutside(true);
        return body;
    }

    void showSheet(Dialog sheet) {
        sheet.show();
        int width = Math.min(dp(420), getResources().getDisplayMetrics().widthPixels - dp(32));
        sheet.getWindow().setLayout(width, AUTO);
    }

    LinearLayout action(String title, int icon, int bg, int fg, View.OnClickListener tap) {
        LinearLayout b = box(true);
        b.setGravity(Gravity.CENTER);
        b.setBackground(ripple(bg, 17, bg == SURFACE ? LINE : 0));
        b.setMinimumHeight(dp(52));
        b.setPadding(dp(10), dp(12), dp(10), dp(12));
        b.setContentDescription(title);
        b.setFocusable(true);
        b.setOnClickListener(tap);
        TextView t = center(title, 16, fg, true);
        if (icon != 0) {
            t.setCompoundDrawablesWithIntrinsicBounds(new Glyph(icon, fg, dp(22)), null, null, null);
            t.setCompoundDrawablePadding(dp(9));
        }
        put(b, t, AUTO, AUTO, 0);
        return b;
    }

    static final class Glyph extends Drawable {
        static final int WAVE = 1, QR = 2, MIC = 3, MUTED = 4, STOP = 5, DOT = 6, TICK = 7, PHONES = 8,
                LOGO = 9, GLOBE = 10, CONTRAST = 11, SUN = 12, MOON = 13;
        private final int type, size;
        private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
        Glyph(int type, int color, int size) {
            this.type = type;
            this.size = size;
            p.setColor(color);
            p.setStrokeCap(Paint.Cap.ROUND);
            p.setStrokeJoin(Paint.Join.ROUND);
        }
        @Override public int getIntrinsicWidth() { return size; }
        @Override public int getIntrinsicHeight() { return size; }
        @Override public int getOpacity() { return PixelFormat.TRANSLUCENT; }
        @Override public void setAlpha(int a) { p.setAlpha(a); }
        @Override public void setColorFilter(ColorFilter f) { p.setColorFilter(f); }
        @Override public void draw(Canvas c) {
            c.save();
            c.translate(getBounds().left, getBounds().top);
            c.scale(getBounds().width()/24f, getBounds().height()/24f);
            p.setStyle(Paint.Style.STROKE);
            p.setStrokeWidth(2);
            switch (type) {
                case CONTRAST:
                    c.drawCircle(12,12,9,p);
                    p.setStyle(Paint.Style.FILL);
                    c.drawArc(3,3,21,21,-90,180,true,p);
                    break;
                case SUN:
                    c.drawCircle(12,12,5,p);
                    for (int i = 0; i < 8; i++) {
                        c.drawLine(12,2,12,4,p);
                        c.rotate(45,12,12);
                    }
                    break;
                case MOON:
                    android.graphics.Path moon = new android.graphics.Path();
                    moon.moveTo(20.8f,14);
                    moon.cubicTo(18.5f,22.7f,6.8f,23.5f,3.8f,15.2f);
                    moon.cubicTo(1.7f,9.5f,5.3f,4.2f,10,3.2f);
                    moon.cubicTo(7.5f,10.6f,13.4f,16.3f,20.8f,14);
                    c.drawPath(moon,p);
                    break;
                case GLOBE:
                    p.setStrokeWidth(1.7f);
                    c.drawCircle(12,12,10,p);
                    c.drawOval(7.5f,2,16.5f,22,p);
                    c.drawLine(2,12,22,12,p);
                    break;
                case WAVE:
                    p.setStrokeWidth(2.6f);
                    c.drawLine(3,10,3,14,p); c.drawLine(7.5f,6,7.5f,18,p);
                    c.drawLine(12,3,12,21,p); c.drawLine(16.5f,8,16.5f,16,p);
                    int color = p.getColor();
                    p.setColor(0xffffad66);
                    c.drawLine(21,10,21,14,p);
                    p.setColor(color);
                    break;
                case PHONES:
                    c.drawArc(3,3,21,21,180,180,false,p);
                    c.drawRoundRect(3,12,8,21,2,2,p);
                    c.drawRoundRect(16,12,21,21,2,2,p);
                    break;
                case LOGO:
                    p.setStyle(Paint.Style.FILL);
                    c.drawRoundRect(8.5f,1,15.5f,14,3.5f,3.5f,p);
                    p.setStyle(Paint.Style.STROKE);
                    p.setStrokeWidth(2.1f);
                    c.drawArc(5,3.5f,19,17.5f,0,180,false,p);
                    c.drawLine(12,17.5f,12,22,p);
                    c.drawLine(9,22,15,22,p);
                    break;
                case QR:
                    c.drawRoundRect(3,3,9.5f,9.5f,1,1,p);
                    c.drawRoundRect(14.5f,3,21,9.5f,1,1,p);
                    c.drawRoundRect(3,14.5f,9.5f,21,1,1,p);
                    c.drawLine(14.5f,14.5f,17,14.5f,p); c.drawLine(21,14.5f,21,17,p);
                    c.drawLine(14.5f,19,14.5f,21,p); c.drawLine(19,21,21,21,p);
                    break;
                case MIC:
                case MUTED:
                    p.setStrokeWidth(1.7f);
                    c.drawRoundRect(9,2,15,14,3,3,p);
                    c.drawArc(5,4,19,18,0,180,false,p);
                    c.drawLine(12,18,12,22,p); c.drawLine(9,22,15,22,p);
                    if (type == MUTED) c.drawLine(3,2,21,20,p);
                    break;
                case STOP:
                    p.setStyle(Paint.Style.FILL);
                    c.drawRoundRect(5,5,19,19,3,3,p); break;
                case DOT:
                    p.setStyle(Paint.Style.FILL);
                    c.drawCircle(12,12,9,p); break;
                case TICK:
                    c.drawLine(4,12,9,17,p); c.drawLine(9,17,20,6,p); break;
            }
            c.restore();
        }
    }
}
