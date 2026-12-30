package mousedz;

import java.awt.BasicStroke;
import java.awt.Color;
import java.awt.Cursor;
import java.awt.Dimension;
import java.awt.Font;
import java.awt.GradientPaint;
import java.awt.Graphics;
import java.awt.Graphics2D;
import java.awt.RenderingHints;
import java.awt.geom.Path2D;
import java.awt.geom.RoundRectangle2D;
import javax.swing.*;
import javax.swing.border.EmptyBorder;
import javax.swing.plaf.basic.BasicComboBoxUI;

final class DesktopStyle {
    static final Color BACKGROUND = new Color(12, 18, 16);
    static final Color SIDEBAR = new Color(16, 25, 21);
    static final Color SURFACE = new Color(22, 34, 28);
    static final Color FIELD = new Color(13, 23, 18);
    static final Color TEXT = new Color(238, 248, 241);
    static final Color MUTED = new Color(168, 190, 177);
    static final Color JADE = new Color(120, 229, 168);
    private static final Color OUTLINE = new Color(61, 91, 75);
    private static final Color DARK_TEXT = new Color(9, 38, 24);
    private static final String FONT = "Segoe UI";

    private DesktopStyle() {}

    static JPanel card(Color fill, int padding, int radius) {
        var panel = new JPanel() {
            @Override protected void paintComponent(Graphics graphics) {
                var g = smooth(graphics);
                try {
                    var shape = new RoundRectangle2D.Double(.5, .5, getWidth() - 1, getHeight() - 1, radius * 2, radius * 2);
                    g.setPaint(new GradientPaint(0, 0, blend(fill, JADE, .035f),
                            getWidth(), getHeight(), fill));
                    g.fill(shape);
                    g.setColor(OUTLINE);
                    g.draw(shape);
                } finally { g.dispose(); }
                super.paintComponent(graphics);
            }
        };
        panel.setOpaque(false);
        panel.setLayout(new BoxLayout(panel, BoxLayout.Y_AXIS));
        panel.setBorder(new EmptyBorder(padding, padding, padding, padding));
        panel.setAlignmentX(JComponent.LEFT_ALIGNMENT);
        return panel;
    }

    static JButton action(String title, boolean primary, boolean navigation) {
        var button = new JButton(title) {
            @Override public Dimension getPreferredSize() {
                var preferred = super.getPreferredSize();
                preferred.width += 15;
                return preferred;
            }

            @Override protected void paintComponent(Graphics graphics) {
                var g = smooth(graphics);
                var model = getModel();
                try {
                    boolean enabled = isEnabled(), selected = isSelected();
                    Color fill = navigation && !selected ? SIDEBAR
                            : primary ? JADE
                            : selected ? new Color(32, 62, 46) : new Color(30, 46, 38);
                    if (!enabled) fill = new Color(27, 37, 32);
                    else if (model.isPressed()) fill = fill.darker();
                    else if (model.isRollover()) fill = blend(fill, Color.WHITE, .09f);

                    var shape = new RoundRectangle2D.Double(.5, .5, getWidth() - 1, getHeight() - 1, 18, 18);
                    g.setColor(fill);
                    g.fill(shape);
                    if (!navigation || selected || model.isRollover() || hasFocus()) {
                        g.setColor(hasFocus() || (selected && enabled) ? JADE : OUTLINE);
                        g.draw(shape);
                    }
                    if (navigation && selected) {
                        g.setColor(JADE);
                        g.fillRoundRect(4, (getHeight() - 16) / 2, 3, 16, 3, 3);
                    }
                    g.setColor(enabled ? primary ? DARK_TEXT : selected ? JADE : TEXT : MUTED);
                    g.setFont(getFont());
                    var metrics = g.getFontMetrics();
                    var insets = getInsets();
                    String text = javax.swing.plaf.basic.BasicGraphicsUtils.getClippedString(this, metrics, getText(),
                            Math.max(0, getWidth() - insets.left - insets.right));
                    int x = navigation ? insets.left : (getWidth() - metrics.stringWidth(text)) / 2;
                    g.drawString(text, x, (getHeight() - metrics.getHeight()) / 2 + metrics.getAscent());
                } finally { g.dispose(); }
            }
        };
        button.setOpaque(false);
        button.setContentAreaFilled(false);
        button.setFocusPainted(false);
        button.setRolloverEnabled(true);
        button.setBorder(new EmptyBorder(9, navigation ? 15 : 13, 9, 13));
        button.setFont(new Font(FONT, primary || navigation ? Font.BOLD : Font.PLAIN, 13));
        button.setAlignmentX(JComponent.LEFT_ALIGNMENT);
        button.setCursor(Cursor.getPredefinedCursor(Cursor.HAND_CURSOR));
        return button;
    }

    static void combo(JComboBox<?> combo) {
        combo.setFont(new Font(FONT, Font.PLAIN, 14));
        combo.setForeground(TEXT);
        combo.setBackground(FIELD);
        combo.setAlignmentX(JComponent.LEFT_ALIGNMENT);
        combo.setBorder(BorderFactory.createCompoundBorder(BorderFactory.createLineBorder(OUTLINE), new EmptyBorder(2, 5, 2, 5)));
        combo.setUI(new BasicComboBoxUI() {
            @Override public void paintCurrentValueBackground(Graphics g, java.awt.Rectangle bounds, boolean focused) {
                g.setColor(focused ? new Color(25, 47, 36) : FIELD);
                g.fillRect(bounds.x, bounds.y, bounds.width, bounds.height);
            }

            @Override public void paintCurrentValue(Graphics graphics, java.awt.Rectangle bounds, boolean focused) {
                var g = smooth(graphics);
                try {
                    g.setColor(comboBox.isEnabled() ? TEXT : MUTED);
                    g.setFont(comboBox.getFont());
                    var metrics = g.getFontMetrics();
                    Object selected = comboBox.getSelectedItem();
                    if (selected != null) {
                        String value = javax.swing.plaf.basic.BasicGraphicsUtils.getClippedString(
                                comboBox, metrics, selected.toString(), Math.max(0, bounds.width - 12));
                        g.drawString(value, bounds.x + 5,
                                bounds.y + (bounds.height - metrics.getHeight()) / 2 + metrics.getAscent());
                    }
                } finally { g.dispose(); }
            }

            @Override protected JButton createArrowButton() {
                var arrow = new JButton() {
                    @Override protected void paintComponent(Graphics graphics) {
                        var g = smooth(graphics);
                        try {
                            g.setColor(JADE);
                            g.setStroke(new BasicStroke(1.7f, BasicStroke.CAP_ROUND, BasicStroke.JOIN_ROUND));
                            double x = getWidth() / 2.0, y = getHeight() / 2.0;
                            var chevron = new Path2D.Double();
                            chevron.moveTo(x - 4, y - 2);
                            chevron.lineTo(x, y + 2);
                            chevron.lineTo(x + 4, y - 2);
                            g.draw(chevron);
                        } finally { g.dispose(); }
                    }
                };
                arrow.setPreferredSize(new Dimension(24, 24));
                arrow.setBorderPainted(false);
                arrow.setContentAreaFilled(false);
                arrow.setOpaque(false);
                return arrow;
            }
        });
        combo.setRenderer(new DefaultListCellRenderer() {
            @Override public java.awt.Component getListCellRendererComponent(JList<?> list, Object value, int index,
                                                                              boolean selected, boolean focus) {
                super.getListCellRendererComponent(list, value, index, selected, focus);
                setBorder(new EmptyBorder(4, 5, 4, 5));
                setBackground(selected ? new Color(32, 62, 46) : FIELD);
                setForeground(selected ? JADE : TEXT);
                return this;
            }
        });
    }

    static void checkBox(JCheckBox check) {
        check.setOpaque(false);
        check.setForeground(TEXT);
        check.setFont(new Font(FONT, Font.PLAIN, 14));
        check.setBorder(new EmptyBorder(6, 0, 6, 0));
        check.setAlignmentX(JComponent.LEFT_ALIGNMENT);
    }

    private static Graphics2D smooth(Graphics graphics) {
        var copy = (Graphics2D) graphics.create();
        copy.setRenderingHint(RenderingHints.KEY_ANTIALIASING, RenderingHints.VALUE_ANTIALIAS_ON);
        return copy;
    }

    private static Color blend(Color a, Color b, float fraction) {
        float rest = 1 - fraction;
        return new Color(Math.round(a.getRed() * rest + b.getRed() * fraction),
                Math.round(a.getGreen() * rest + b.getGreen() * fraction),
                Math.round(a.getBlue() * rest + b.getBlue() * fraction));
    }
}
