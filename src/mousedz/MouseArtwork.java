package mousedz;

import java.awt.BasicStroke;
import java.awt.Color;
import java.awt.GradientPaint;
import java.awt.Graphics;
import java.awt.Graphics2D;
import java.awt.RenderingHints;
import java.awt.geom.Path2D;
import java.awt.geom.RoundRectangle2D;
import java.awt.image.BufferedImage;
import java.util.List;
import javax.swing.JComponent;
import javax.swing.Timer;

final class MouseArtwork {
    private MouseArtwork() {}

    static List<BufferedImage> icons() {
        return List.of(frame(16, 0), frame(24, 0), frame(32, 0), frame(48, 0), frame(64, 0), frame(128, 0));
    }

    static BufferedImage frame(int size, double phase) {
        var image = new BufferedImage(size, size, BufferedImage.TYPE_INT_ARGB);
        var graphics = image.createGraphics();
        try { paint(graphics, size, phase); }
        finally { graphics.dispose(); }
        return image;
    }

    private static void paint(Graphics2D g, int size, double phase) {
        g.setRenderingHint(RenderingHints.KEY_ANTIALIASING, RenderingHints.VALUE_ANTIALIAS_ON);
        g.scale(size / 128.0, size / 128.0);
        var tile = new RoundRectangle2D.Double(4, 4, 120, 120, 34, 34);
        g.setPaint(new GradientPaint(12, 5, new Color(24, 43, 35), 108, 124, new Color(8, 14, 12)));
        g.fill(tile);
        g.setColor(new Color(63, 115, 91));
        g.setStroke(new BasicStroke(3));
        g.draw(tile);
        g.translate(0, -1.6 * Math.sin(2 * Math.PI * phase));

        var cable = new Path2D.Double();
        cable.moveTo(65, 34);
        cable.curveTo(65, 25, 77, 27, 77, 19);
        cable.curveTo(77, 14, 72, 14, 68, 16);
        g.setColor(new Color(154, 247, 196));
        g.setStroke(new BasicStroke(5, BasicStroke.CAP_ROUND, BasicStroke.JOIN_ROUND));
        g.draw(cable);

        g.setColor(new Color(1, 8, 5, 130));
        g.fillOval(28, 96, 72, 18);
        var shell = new RoundRectangle2D.Double(28, 30, 72, 82, 60, 57);
        g.setPaint(new GradientPaint(29, 30, new Color(141, 247, 188), 96, 110, new Color(47, 169, 110)));
        g.fill(shell);
        g.setStroke(new BasicStroke(3));
        g.setColor(new Color(184, 255, 212));
        g.draw(shell);

        g.setColor(new Color(17, 65, 44));
        g.setStroke(new BasicStroke(3.5f, BasicStroke.CAP_ROUND, BasicStroke.JOIN_ROUND));
        g.drawLine(64, 33, 64, 63);
        g.drawLine(34, 64, 94, 64);
        g.fillRoundRect(58, 41, 12, 16, 11, 11);
        g.setColor(new Color(211, 255, 222));
        g.fillRoundRect(61, 43, 6, 7, 5, 5);

        boolean blink = phase >= .79 && phase <= .88;
        int eyeHeight = blink ? 3 : 9;
        g.setColor(new Color(9, 34, 24));
        g.fillRoundRect(46, 79, 7, eyeHeight, 7, 7);
        g.fillRoundRect(75, 79, 7, eyeHeight, 7, 7);
        g.setStroke(new BasicStroke(2.8f, BasicStroke.CAP_ROUND, BasicStroke.JOIN_ROUND));
        g.drawArc(58, 80, 12, 11, 205, 130);
    }

    static final class Mascot extends JComponent {
        private double phase;
        private final Timer timer = new Timer(75, event -> {
            phase = (phase + .025) % 1.0;
            repaint();
        });

        Mascot() {
            setPreferredSize(new java.awt.Dimension(46, 46));
            setMinimumSize(getPreferredSize());
            addHierarchyListener(event -> {
                if (isShowing()) timer.start();
                else timer.stop();
            });
        }

        @Override protected void paintComponent(Graphics graphics) {
            int size = Math.min(getWidth(), getHeight());
            var g = (Graphics2D) graphics.create();
            try {
                g.translate((getWidth() - size) / 2.0, (getHeight() - size) / 2.0);
                MouseArtwork.paint(g, size, phase);
            } finally { g.dispose(); }
        }
    }
}
