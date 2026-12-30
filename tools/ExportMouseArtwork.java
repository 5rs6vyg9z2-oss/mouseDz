package mousedz;

import java.io.ByteArrayOutputStream;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import javax.imageio.IIOImage;
import javax.imageio.ImageIO;
import javax.imageio.ImageTypeSpecifier;
import javax.imageio.metadata.IIOMetadataNode;

public final class ExportMouseArtwork {
    public static void main(String[] args) throws Exception {
        if (args.length != 2) throw new IllegalArgumentException("Informe os destinos .ico e .gif.");
        writeIcon(Path.of(args[0]));
        writeAnimation(Path.of(args[1]));
    }

    private static void writeIcon(Path file) throws Exception {
        var icons = MouseArtwork.icons();
        var images = new ArrayList<byte[]>();
        for (var image : icons) {
            var png = new ByteArrayOutputStream();
            ImageIO.write(image, "png", png);
            images.add(png.toByteArray());
        }
        int offset = 6 + icons.size() * 16;
        var output = ByteBuffer.allocate(offset + images.stream().mapToInt(png -> png.length).sum())
                .order(ByteOrder.LITTLE_ENDIAN);
        output.putShort((short) 0).putShort((short) 1).putShort((short) icons.size());
        for (int i = 0; i < icons.size(); i++) {
            int size = icons.get(i).getWidth(), length = images.get(i).length;
            output.put((byte) size).put((byte) size).putShort((short) 0)
                    .putShort((short) 1).putShort((short) 32).putInt(length).putInt(offset);
            offset += length;
        }
        images.forEach(output::put);
        Files.write(file, output.array());
    }

    private static void writeAnimation(Path file) throws Exception {
        var writer = ImageIO.getImageWritersByFormatName("gif").next();
        try (var bytes = Files.newOutputStream(file);
             var stream = ImageIO.createImageOutputStream(bytes)) {
            writer.setOutput(stream);
            writer.prepareWriteSequence(null);
            for (int frame = 0; frame < 20; frame++) {
                var image = MouseArtwork.frame(64, frame / 20.0);
                var options = writer.getDefaultWriteParam();
                var metadata = writer.getDefaultImageMetadata(ImageTypeSpecifier.createFromRenderedImage(image), options);
                String format = metadata.getNativeMetadataFormatName();
                var root = (IIOMetadataNode) metadata.getAsTree(format);
                var control = (IIOMetadataNode) root.getElementsByTagName("GraphicControlExtension").item(0);
                control.setAttribute("disposalMethod", "restoreToBackgroundColor");
                control.setAttribute("delayTime", "15");
                if (frame == 0) {
                    var extensions = new IIOMetadataNode("ApplicationExtensions");
                    var loop = new IIOMetadataNode("ApplicationExtension");
                    loop.setAttribute("applicationID", "NETSCAPE");
                    loop.setAttribute("authenticationCode", "2.0");
                    loop.setUserObject(new byte[]{1, 0, 0});
                    extensions.appendChild(loop);
                    root.appendChild(extensions);
                }
                metadata.setFromTree(format, root);
                writer.writeToSequence(new IIOImage(image, null, metadata), options);
            }
            writer.endWriteSequence();
        } finally {
            writer.dispose();
        }
    }
}
