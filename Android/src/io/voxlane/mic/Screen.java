package io.voxlane.mic;

import android.app.Activity;
import android.content.res.ColorStateList;
import android.graphics.Canvas;
import android.graphics.ColorFilter;
import android.graphics.Paint;
import android.graphics.PixelFormat;
import android.graphics.Typeface;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.os.Build;
import android.view.Gravity;
import android.view.View;
import android.view.WindowInsets;
import android.widget.LinearLayout;
import android.widget.TextView;

abstract class Screen extends Activity {
    @Override protected void attachBaseContext(android.content.Context base) {
        super.attachBaseContext(I18n.localized(base));
    }

    static final int BG = 0xffeceeff, SURFACE = 0xffffffff, LINE = 0xffdfe2f5,
            INK = 0xff181934, SUB = 0xff5d617e, BLUE = 0xff4744ed, ON_BLUE = 0xffffffff,
            ORANGE = 0xffff8134, PALE = 0xfff2f3ff, RED = 0xffb3363b;
    static final int FULL = -1, AUTO = -2;

    int dp(float d) { return Math.round(d * getResources().getDisplayMetrics().density); }

    void show(View root) {
        root.setBackgroundColor(BG);
        if (Build.VERSION.SDK_INT >= 30) {
            getWindow().setDecorFitsSystemWindows(false);
            root.setOnApplyWindowInsetsListener((v, wi) -> {
                android.graphics.Insets in = wi.getInsets(WindowInsets.Type.systemBars()
                        | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime());
                v.setPadding(in.left, in.top, in.right, in.bottom);
                return wi;
            });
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
        return new RippleDrawable(ColorStateList.valueOf(bg == BLUE ? 0x33ffffff : 0x244744ed),
                panel(bg, radius, stroke), panel(INK, radius, 0));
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
        static final int WAVE = 1, QR = 2, MIC = 3, MUTED = 4, STOP = 5, DOT = 6, TICK = 7, PHONES = 8, LOGO = 9, GLOBE = 10;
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
