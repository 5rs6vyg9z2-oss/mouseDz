package mousedz;

import java.awt.*;
import java.awt.datatransfer.DataFlavor;
import java.awt.datatransfer.StringSelection;
import java.awt.event.WindowAdapter;
import java.awt.event.WindowEvent;
import java.io.IOException;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.NetworkInterface;
import java.net.ServerSocket;
import java.net.Socket;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Collections;
import java.util.HashSet;
import java.util.LinkedHashSet;
import java.util.Objects;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.concurrent.atomic.AtomicReference;
import javax.swing.*;
import javax.swing.border.EmptyBorder;

public final class Desktop {
    private static final int PORT = 48765;
    private static final Color BACKGROUND = new Color(16, 20, 22);
    private static final Color SIDEBAR = new Color(16, 16, 16);
    private static final Color SURFACE = new Color(26, 31, 33);
    private static final Color TEXT = new Color(241, 245, 243);
    private static final Color JADE = new Color(85, 201, 149);

    private final Path profile;
    private final DesktopIdentity identity;
    private final DesktopSettings settings;
    private final WindowsInput input;
    private final DragEdge drag;
    private final JFrame frame = new JFrame("mouseDz · Java " + DesktopUpdates.VERSION);
    private final JPanel pages = new JPanel(new CardLayout());
    private final JLabel status = new JLabel("Pronto. Cole um convite ou gere um para receber controle.");
    private final JLabel connected = new JLabel();
    private final JTextArea invitation = new JTextArea(3, 20);
    private final JComboBox<Peer> computers = new JComboBox<>();
    private final JComboBox<String> edge = new JComboBox<>(new String[]{"À direita deste PC", "À esquerda deste PC"});
    private final JButton connect = button("Conectar");
    private final JButton receive = button("Gerar convite e receber");
    private final JButton copy = button("Copiar convite");
    private final JButton save = button("Salvar arquivo…");
    private final JCheckBox shareText = new JCheckBox("Sincronizar textos copiados");
    private final JCheckBox receiveFiles = new JCheckBox("Permitir pedidos de recebimento de arquivos");
    private final JCheckBox automatic = new JCheckBox("Reconectar automaticamente");
    private final JButton sendFile = button("Enviar arquivo…");
    private final JButton cancelTransfer = button("Cancelar transferência");
    private final JLabel sharingStatus = new JLabel();
    private final Timer clipboardTimer = new Timer(500, event -> pollClipboard());
    private final Timer reconnectTimer = new Timer(10_000, event -> reconnect());
    private final Timer updateTimer = new Timer(15 * 60_000, event -> checkUpdates(false));
    private final AtomicBoolean readingClipboard = new AtomicBoolean();
    private final Object clipboardGate = new Object();
    private volatile TextSharing sharing;
    private String lastClipboard;
    private final HashSet<String> trusted = new HashSet<>();
    private final AtomicReference<Socket> pending = new AtomicReference<>();
    private volatile ServerSocket listener;
    private PeerDiscovery discovery;
    private volatile long connectionGeneration;
    private volatile Peer active;
    private Invite ownInvite;
    private boolean updatingSelection, connecting, closed;
    private boolean reconnectWanted;
    private boolean checkingUpdate;
    private DesktopUpdates.Candidate update;
    private TrayIcon tray;

    private record Peer(String name, String pin, String address, int edge, boolean receiver, Invite invite, InputSession session) {
        @Override public String toString() { return name; }
    }

    static void open(Path profile, Path oldIdentity, boolean hidden, String updateToken) throws Exception {
        var identity = DesktopIdentity.load(profile, oldIdentity);
        var settings = new DesktopSettings(profile, oldIdentity.resolveSibling("preferences.xml"));
        SwingUtilities.invokeLater(() -> {
            try {
                new Desktop(profile, identity, settings).show(hidden);
                DesktopUpdates.ready(profile, updateToken);
            }
            catch (Exception failure) { JOptionPane.showMessageDialog(null, failure.getMessage(), "mouseDz", JOptionPane.ERROR_MESSAGE); }
        });
    }

    public static void main(String[] args) throws Exception {
        Path local = Path.of(Objects.requireNonNull(System.getenv("LOCALAPPDATA")));
        Path profile = local.resolve("mouseDz-java");
        Files.createDirectories(profile);
        if (DesktopUpdates.handleStart(profile, args)) return;
        var lockFile = java.nio.channels.FileChannel.open(profile.resolve("desktop.lock"),
                java.nio.file.StandardOpenOption.CREATE, java.nio.file.StandardOpenOption.WRITE);
        var lock = lockFile.tryLock();
        if (lock == null) { lockFile.close(); return; }
        Runtime.getRuntime().addShutdownHook(new Thread(() -> {
            try { lock.release(); lockFile.close(); } catch (IOException ignored) {}
        }));
        String token = args.length == 2 && args[0].equals("--updated-java") ? args[1] : null;
        open(profile, local.resolve("mouseDz").resolve("identity.dpapi"),
                java.util.List.of(args).contains("--startup"), token);
    }

    private Desktop(Path profile, DesktopIdentity identity, DesktopSettings settings) throws Exception {
        this.profile = profile;
        this.identity = identity;
        this.settings = settings;
        trusted.addAll(settings.importedPins);
        String imported = settings.get("ImportedPins");
        for (String pin : imported.split(",")) {
            if (trusted.size() >= 32) break;
            if (pin.matches("[0-9A-F]{64}")) trusted.add(pin);
        }
        Path known = profile.resolve("trusted.txt");
        if (Files.isRegularFile(known) && Files.size(known) <= 4096)
            Files.readAllLines(known).stream().filter(pin -> pin.matches("[0-9A-F]{64}"))
                    .limit(Math.max(0, 32 - trusted.size())).forEach(trusted::add);
        input = new WindowsInput(packet -> {
            Peer peer = active;
            if (peer != null) peer.session().send(packet);
        }, this::message);
        drag = new DragEdge(frame, input, profile, receiveFiles::isSelected, this::message);
    }

    private void show(boolean hidden) {
        frame.setDefaultCloseOperation(WindowConstants.DISPOSE_ON_CLOSE);
        frame.addWindowListener(new WindowAdapter() {
            @Override public void windowClosed(WindowEvent event) {
                closed = true;
                clipboardTimer.stop();
                reconnectTimer.stop();
                updateTimer.stop();
                disconnect();
                drag.close();
                input.close();
                if (tray != null) SystemTray.getSystemTray().remove(tray);
            }
        });
        JPanel root = new JPanel(new BorderLayout());
        root.setBackground(BACKGROUND);
        JPanel sidebar = stack(SIDEBAR);
        sidebar.setPreferredSize(new Dimension(218, 0));
        sidebar.add(label("mouseDz", JADE, 25));
        sidebar.add(Box.createVerticalStrut(22));
        navigation(sidebar, "Controlar outro PC", "control");
        navigation(sidebar, "Receber controle", "receive");
        navigation(sidebar, "Preferências", "settings");
        navigation(sidebar, "Compartilhar", "sharing");
        root.add(sidebar, BorderLayout.WEST);
        var content = new JPanel(new BorderLayout(0, 12));
        content.setBackground(BACKGROUND);
        content.setBorder(new EmptyBorder(20, 20, 20, 20));
        pages.add(controlPage(), "control");
        pages.add(receivePage(), "receive");
        pages.add(settingsPage(), "settings");
        pages.add(sharingPage(), "sharing");
        content.add(pages);
        status.setForeground(TEXT);
        var footer = stack(SURFACE);
        footer.add(label("Conexão", JADE, 13));
        footer.add(status);
        footer.add(label("Ctrl + Alt + F12 · voltar ao controle local", TEXT, 12));
        content.add(footer, BorderLayout.SOUTH);
        root.add(content);
        frame.setContentPane(root);
        frame.setSize(900, 680);
        frame.setMinimumSize(new Dimension(790, 590));
        frame.setLocationRelativeTo(null);
        frame.setVisible(true);
        installTray();
        if (hidden && tray != null) frame.setVisible(false);
        clipboardTimer.start();
        var caption = new com.sun.jna.ptr.IntByReference(0x101010);
        var titleText = new com.sun.jna.ptr.IntByReference(0xF3F5F1);
        var handle = com.sun.jna.Native.getWindowPointer(frame);
        Dwm.INSTANCE.DwmSetWindowAttribute(handle, 35, caption, Integer.BYTES);
        Dwm.INSTANCE.DwmSetWindowAttribute(handle, 36, titleText, Integer.BYTES);
        Dwm.INSTANCE.DwmSetWindowAttribute(handle, 33, new com.sun.jna.ptr.IntByReference(2), Integer.BYTES);
        reconnectWanted = automatic.isSelected();
        reconnectTimer.start();
        reconnect();
        updateTimer.start();
        checkUpdates(false);
    }

    private void installTray() {
        if (!SystemTray.isSupported()) return;
        var icon = new java.awt.image.BufferedImage(24, 24, java.awt.image.BufferedImage.TYPE_INT_ARGB);
        var graphics = icon.createGraphics();
        graphics.setColor(JADE);
        graphics.fillRoundRect(1, 1, 22, 22, 8, 8);
        graphics.setColor(SIDEBAR);
        graphics.setFont(new Font("Segoe UI", Font.BOLD, 16));
        graphics.drawString("D", 6, 18);
        graphics.dispose();
        var menu = new PopupMenu();
        var open = new MenuItem("Abrir");
        open.addActionListener(event -> restoreWindow());
        var local = new MenuItem("Voltar ao controle local");
        local.addActionListener(event -> input.returnLocal());
        var exit = new MenuItem("Sair");
        exit.addActionListener(event -> frame.dispose());
        menu.add(open);
        menu.add(local);
        menu.add(exit);
        var item = new TrayIcon(icon, "mouseDz Java", menu);
        item.setImageAutoSize(true);
        item.addActionListener(event -> restoreWindow());
        try {
            SystemTray.getSystemTray().add(item);
            tray = item;
            frame.addWindowStateListener(event -> {
                if ((event.getNewState() & Frame.ICONIFIED) != 0) frame.setVisible(false);
            });
        } catch (AWTException ignored) { /* Leave the regular Windows taskbar available. */ }
    }

    private void restoreWindow() {
        frame.setVisible(true);
        frame.setExtendedState(Frame.NORMAL);
        frame.toFront();
    }

    private interface Dwm extends com.sun.jna.win32.StdCallLibrary {
        Dwm INSTANCE = com.sun.jna.Native.load("dwmapi", Dwm.class);
        int DwmSetWindowAttribute(com.sun.jna.Pointer handle, int attribute,
                                  com.sun.jna.ptr.IntByReference value, int size);
    }

    private JPanel controlPage() {
        var page = stack(SURFACE);
        page.add(label("Conectar a outro PC", TEXT, 24));
        page.add(label("No outro PC, abra Receber controle e copie o convite.", TEXT, 14));
        connected.setForeground(JADE);
        page.add(connected);
        computers.setMaximumSize(new Dimension(280, 32));
        computers.addActionListener(event -> {
            if (updatingSelection) return;
            if (input.busy() || drag.busy() || (sharing != null && sharing.files.busy())) {
                refresh(); message("Volte ao controle local e conclua a transferência antes de trocar de PC.");
            }
            else select((Peer) computers.getSelectedItem());
        });
        page.add(computers);
        page.add(label("Convite do outro PC", TEXT, 14));
        invitation.setBackground(BACKGROUND);
        invitation.setForeground(TEXT);
        invitation.setCaretColor(JADE);
        invitation.setLineWrap(true);
        invitation.setText(settings.get("LastInvite"));
        var scroll = new JScrollPane(invitation);
        scroll.setMaximumSize(new Dimension(Integer.MAX_VALUE, 90));
        scroll.setAlignmentX(Component.LEFT_ALIGNMENT);
        page.add(scroll);
        var paste = button("Colar convite");
        paste.addActionListener(event -> {
            try { invitation.setText((String) clipboard().getData(DataFlavor.stringFlavor)); }
            catch (Exception failure) { message("Copie um convite válido primeiro."); }
        });
        var open = button("Abrir arquivo…");
        open.addActionListener(event -> chooseFile(false));
        page.add(row(paste, open));
        page.add(label("Onde fica a tela do outro PC?", TEXT, 14));
        edge.setMaximumSize(new Dimension(240, 32));
        edge.setSelectedIndex(settings.get("Edge").equals("1") ? 1 : 0);
        page.add(edge);
        connect.addActionListener(event -> startConnecting());
        var stop = button("Desconectar todos");
        stop.addActionListener(event -> disconnect());
        page.add(row(connect, stop));
        refresh();
        return page;
    }

    private JPanel settingsPage() {
        var page = stack(SURFACE);
        page.add(label("Preferências", TEXT, 24));
        automatic.setOpaque(false);
        automatic.setForeground(TEXT);
        automatic.setSelected(settings.enabled("AutoReconnect"));
        automatic.addActionListener(event -> {
            reconnectWanted = automatic.isSelected();
            settings.put("AutoReconnect", reconnectWanted);
            saveSettings();
            reconnect();
        });
        var startup = new JCheckBox("Iniciar com o Windows", DesktopSettings.startupEnabled());
        startup.setOpaque(false);
        startup.setForeground(TEXT);
        startup.addActionListener(event -> {
            try { DesktopSettings.setStartup(startup.isSelected()); }
            catch (RuntimeException failure) {
                startup.setSelected(DesktopSettings.startupEnabled());
                message("Não foi possível alterar a inicialização.");
            }
        });
        var forget = button("Esquecer computadores autorizados");
        forget.addActionListener(event -> {
            if (JOptionPane.showConfirmDialog(frame, "Desconectar e esquecer os PCs salvos?", "mouseDz",
                    JOptionPane.YES_NO_OPTION) != JOptionPane.YES_OPTION) return;
            disconnect();
            trusted.clear();
            settings.put("ImportedPins", "");
            settings.put("LastInvite", "");
            invitation.setText("");
            try { Files.deleteIfExists(profile.resolve("trusted.txt")); }
            catch (IOException failure) { message("Não foi possível remover as autorizações do disco."); }
            saveSettings();
        });
        page.add(automatic);
        page.add(startup);
        var check = button("Buscar atualizações");
        check.addActionListener(event -> checkUpdates(true));
        page.add(row(check, forget));
        return page;
    }

    private void checkUpdates(boolean manual) {
        if (closed || checkingUpdate || update != null) return;
        checkingUpdate = true;
        if (manual) message("Buscando atualizações…");
        Thread.ofVirtual().start(() -> {
            try {
                var candidate = DesktopUpdates.check(profile);
                SwingUtilities.invokeLater(() -> {
                    checkingUpdate = false;
                    if (closed) return;
                    update = candidate;
                    if (candidate != null) message("Atualização pronta. Aguardando o controle e as transferências ficarem livres.");
                    else if (manual) message("O MouseDZ Java está atualizado.");
                });
            } catch (Exception failure) {
                SwingUtilities.invokeLater(() -> {
                    checkingUpdate = false;
                    if (manual && !closed) message("Não foi possível verificar atualizações: " + failure.getMessage());
                });
            }
        });
    }

    private void installReadyUpdate() {
        if (update == null || closed || input.busy() || drag.busy() || connecting
                || (sharing != null && sharing.files.busy())) return;
        var candidate = update;
        update = null;
        try {
            DesktopUpdates.launchInstaller(candidate);
            frame.dispose();
        } catch (Exception failure) {
            message("Não foi possível iniciar a atualização: " + failure.getMessage());
        }
    }

    private JPanel receivePage() {
        var page = stack(SURFACE);
        page.add(label("Receber controle", TEXT, 24));
        page.add(label("Gere um convite e envie para o computador que vai controlar este PC.", TEXT, 14));
        receive.addActionListener(event -> startReceiving());
        copy.addActionListener(event -> {
            if (ownInvite != null) clipboard().setContents(new StringSelection(ownInvite.encode()), null);
        });
        save.addActionListener(event -> chooseFile(true));
        copy.setEnabled(false);
        save.setEnabled(false);
        page.add(row(receive, copy, save));
        var stop = button("Parar de receber");
        stop.addActionListener(event -> disconnect());
        page.add(row(stop));
        return page;
    }

    private JPanel sharingPage() {
        var page = stack(SURFACE);
        page.add(label("Copiar e colar", TEXT, 24));
        page.add(label("Ative a opção nos dois computadores para compartilhar texto.", TEXT, 14));
        shareText.setOpaque(false);
        shareText.setForeground(TEXT);
        shareText.setSelected(settings.enabled("ShareText"));
        shareText.addActionListener(event -> {
            var current = sharing;
            synchronized (clipboardGate) { lastClipboard = null; }
            if (current != null) current.allow(shareText.isSelected());
            settings.put("ShareText", shareText.isSelected());
            saveSettings();
        });
        page.add(shareText);
        receiveFiles.setOpaque(false);
        receiveFiles.setForeground(TEXT);
        receiveFiles.setSelected(settings.enabled("ReceiveFiles"));
        receiveFiles.addActionListener(event -> {
            var current = sharing;
            boolean enabled = receiveFiles.isSelected();
            if (current != null) Thread.ofVirtual().start(() -> current.allowFiles(enabled));
            settings.put("ReceiveFiles", enabled);
            saveSettings();
        });
        page.add(receiveFiles);
        sendFile.setEnabled(false);
        sendFile.addActionListener(event -> {
            var current = sharing;
            if (current == null || !current.files.canSend()) return;
            var chooser = new JFileChooser();
            if (chooser.showOpenDialog(frame) == JFileChooser.APPROVE_OPTION && sharing == current) {
                Path path = chooser.getSelectedFile().toPath();
                Thread.ofVirtual().start(() -> current.files.sendFile(path));
            }
        });
        cancelTransfer.setEnabled(false);
        cancelTransfer.addActionListener(event -> {
            var current = sharing;
            if (current != null) Thread.ofVirtual().start(current.files::cancel);
        });
        page.add(row(sendFile, cancelTransfer));
        sharingStatus.setForeground(JADE);
        page.add(sharingStatus);
        return page;
    }

    private void startSharing(Peer peer) {
        TextSharing previous = sharing;
        sharing = null;
        drag.bind(null);
        if (previous != null) Thread.ofVirtual().start(previous::close);
        if (peer == null) return;
        synchronized (clipboardGate) { lastClipboard = null; }
        var holder = new AtomicReference<TextSharing>();
        var next = new TextSharing(shareText.isSelected(), receiveFiles.isSelected(), text -> {
            synchronized (clipboardGate) {
                if (sharing != holder.get()) return;
                try {
                    clipboard().setContents(new StringSelection(text), null);
                    lastClipboard = text;
                } catch (IllegalStateException busy) { message("A área de transferência está ocupada."); }
            }
        }, offer -> offer.Drag() ? drag.reserve(holder.get(), offer) : chooseDestination(holder.get(), offer),
                this::message, () -> SwingUtilities.invokeLater(() -> {
            if (sharing == holder.get()) {
                var retry = new Timer(2000, event -> {
                    if (sharing == holder.get() && active == peer && !closed) startSharing(peer);
                });
                retry.setRepeats(false);
                retry.start();
            }
        }));
        holder.set(next);
        sharing = next;
        drag.bind(next);
        next.start(identity, peer.pin(), peer.address(), peer.receiver());
    }

    private java.util.concurrent.CompletableFuture<Path> chooseDestination(TextSharing current, SharingFiles.Offer offer) {
        var answer = new java.util.concurrent.CompletableFuture<Path>();
        SwingUtilities.invokeLater(() -> {
            Path result = null;
            try {
                if (sharing != current || !receiveFiles.isSelected()) return;
                var chooser = new JFileChooser();
                chooser.setDialogTitle("Receber " + offer.Name());
                chooser.setSelectedFile(new java.io.File(offer.Name()));
                if (chooser.showSaveDialog(frame) == JFileChooser.APPROVE_OPTION && sharing == current)
                    result = chooser.getSelectedFile().toPath();
            } finally { answer.complete(result); }
        });
        return answer;
    }

    private void pollClipboard() {
        installReadyUpdate();
        if (closed) return;
        TextSharing current = sharing;
        boolean ready = current != null && current.ready();
        sendFile.setEnabled(current != null && current.files.canSend());
        cancelTransfer.setEnabled(current != null && current.files.busy());
        sharingStatus.setText(ready ? "Texto ativo nos dois PCs." : "Aguardando conexão e permissão dos dois PCs.");
        if (!ready || !readingClipboard.compareAndSet(false, true)) return;
        Thread.ofVirtual().start(() -> {
            try {
                synchronized (clipboardGate) {
                    if (sharing != current || !current.ready()) return;
                    var content = clipboard().getContents(null);
                    if (content == null || !content.isDataFlavorSupported(DataFlavor.stringFlavor)) return;
                    String text = (String) content.getTransferData(DataFlavor.stringFlavor);
                    if (lastClipboard != null && !lastClipboard.equals(text)) current.send(text);
                    lastClipboard = text.length() <= TextSharing.MAX_TEXT ? text : null;
                }
            } catch (Exception ignored) {
                // The next poll retries a busy or unavailable clipboard.
            } finally { readingClipboard.set(false); }
        });
    }

    private void chooseFile(boolean writing) {
        var choice = new JFileChooser();
        if (writing && ownInvite != null) choice.setSelectedFile(new java.io.File(ownInvite.name() + ".mouseDz"));
        int result = writing ? choice.showSaveDialog(frame) : choice.showOpenDialog(frame);
        if (result != JFileChooser.APPROVE_OPTION) return;
        Path file = choice.getSelectedFile().toPath();
        try {
            if (writing && ownInvite != null) {
                if (Files.exists(file) && JOptionPane.showConfirmDialog(frame, "Substituir o arquivo existente?",
                        "Salvar convite", JOptionPane.YES_NO_OPTION) != JOptionPane.YES_OPTION) return;
                Files.writeString(file, ownInvite.encode());
            } else if (Files.size(file) <= 8192) invitation.setText(Files.readString(file));
            else message("O arquivo é maior que um convite válido.");
        } catch (IOException failure) { message(failure.getMessage()); }
    }

    private void startConnecting() {
        reconnectWanted = automatic.isSelected();
        var parsed = Invite.parse(invitation.getText());
        if (parsed.isEmpty()) { message("Cole o convite gerado pelo outro PC."); return; }
        Invite invite = parsed.get();
        if (invite.fingerprint().equals(identity.fingerprint())) { message("Este convite pertence a este PC."); return; }
        for (int i = 0; i < computers.getItemCount(); i++)
            if (computers.getItemAt(i).pin().equals(invite.fingerprint())) { message("Esse PC já está conectado."); return; }
        if (listener != null || connecting) { message("Encerre o modo Receber antes de conectar."); return; }
        int side = edge.getSelectedIndex();
        long generation = ++connectionGeneration;
        connecting = true;
        refresh();
        message("Conectando a " + invite.name() + "…");
        Thread.ofVirtual().start(() -> {
            try {
                Socket transport = dial(invite, generation);
                if (transport == null) return;
                ControlChannel channel;
                try {
                    channel = ControlChannel.open(transport, identity.keys(), identity.password(), invite.fingerprint(), false);
                } catch (Exception failure) {
                    pending.compareAndSet(transport, null);
                    closeSocket(transport);
                    throw failure;
                }
                SwingUtilities.invokeLater(() -> {
                    if (connectionGeneration != generation || !pending.compareAndSet(transport, null) || closed) {
                        closeSocket(transport);
                        return;
                    }
                    connecting = false;
                    attach(invite.name(), invite.fingerprint(), side, false, invite, channel);
                });
            } catch (Exception failure) {
                SwingUtilities.invokeLater(() -> {
                    if (connectionGeneration != generation || closed) return;
                    connecting = false;
                    refresh();
                    message("Não foi possível conectar. " + failure.getMessage());
                });
            }
        });
    }

    private Socket dial(Invite invite, long generation) throws IOException {
        var addresses = new LinkedHashSet<String>();
        String found = PeerDiscovery.find(invite.fingerprint(), () -> connectionGeneration != generation);
        if (found != null) addresses.add(found);
        addresses.addAll(invite.addresses());
        if (invite.name().matches("[A-Za-z0-9](?:[A-Za-z0-9.-]{0,62}[A-Za-z0-9])?")) addresses.add(invite.name());
        for (String address : addresses) {
            if (connectionGeneration != generation) return null;
            var candidate = new Socket();
            if (!pending.compareAndSet(null, candidate)) { closeSocket(candidate); return null; }
            if (connectionGeneration != generation) {
                pending.compareAndSet(candidate, null);
                closeSocket(candidate);
                return null;
            }
            try {
                candidate.connect(new InetSocketAddress(address, PORT), 2500);
                return candidate;
            } catch (IOException failure) {
                pending.compareAndSet(candidate, null);
                closeSocket(candidate);
            }
        }
        throw new IOException("Verifique a rede e o modo Receber no outro PC.");
    }

    private void startReceiving() {
        if (listener != null || connecting || active != null) {
            message("Desconecte os PCs antes de ativar Receber.");
            return;
        }
        try {
            var addresses = Collections.list(NetworkInterface.getNetworkInterfaces()).stream()
                    .flatMap(adapter -> adapter.inetAddresses())
                    .filter(address -> address instanceof Inet4Address && !address.isLoopbackAddress())
                    .map(InetAddress::getHostAddress).distinct().limit(16).toList();
            if (addresses.isEmpty()) throw new IOException("Conecte o PC ao Wi-Fi ou cabo.");
            ownInvite = new Invite(InetAddress.getLocalHost().getHostName(), addresses, identity.fingerprint());
            var server = new ServerSocket(PORT);
            listener = server;
            reconnectWanted = automatic.isSelected();
            settings.put("ReceiveMode", true);
            saveSettings();
            try { discovery = new PeerDiscovery(identity.fingerprint()); }
            catch (java.net.SocketException ignored) { /* Manual addresses remain usable. */ }
            receive.setEnabled(false);
            copy.setEnabled(true);
            save.setEnabled(true);
            message("Convite pronto. Copie e envie para o outro PC.");
            Thread.ofVirtual().start(() -> accept(server));
        } catch (IOException | IllegalArgumentException failure) { message(failure.getMessage()); }
    }

    private void accept(ServerSocket server) {
        while (!server.isClosed()) {
            try {
                Socket transport = server.accept();
                if (listener != server || active != null || !pending.compareAndSet(null, transport)) {
                    closeSocket(transport);
                    continue;
                }
                try {
                    var pin = new AtomicReference<String>();
                    var channel = ControlChannel.open(transport, identity.keys(), identity.password(), true, fingerprint -> {
                        if (!authorize(server, fingerprint)) return false;
                        pin.set(fingerprint);
                        return true;
                    });
                    SwingUtilities.invokeLater(() -> {
                        if (!pending.compareAndSet(transport, null) || listener != server || closed || active != null) {
                            closeSocket(transport);
                            return;
                        }
                        attach("PC controlador", pin.get(), 0, true, null, channel);
                    });
                } catch (Exception failure) {
                    pending.compareAndSet(transport, null);
                    closeSocket(transport);
                    if (listener == server) message("Conexão recusada ou encerrada.");
                }
            } catch (IOException failure) {
                if (listener == server) message(failure.getMessage());
                return;
            }
        }
    }

    private boolean authorize(ServerSocket server, String fingerprint) {
        var accepted = new AtomicReference<>(false);
        try {
            SwingUtilities.invokeAndWait(() -> {
                if (listener != server || closed) return;
                if (trusted.contains(fingerprint)) { accepted.set(true); return; }
                int result = JOptionPane.showConfirmDialog(frame,
                        "Outro computador pediu controle. Permita somente se você acabou de iniciar a conexão.\n\nIdentidade: " + fingerprint,
                        "Autorizar computador", JOptionPane.YES_NO_OPTION, JOptionPane.QUESTION_MESSAGE);
                if (result != JOptionPane.YES_OPTION || listener != server) return;
                if (trusted.size() >= 32) trusted.remove(trusted.iterator().next());
                trusted.add(fingerprint);
                try {
                    Files.createDirectories(profile);
                    Files.write(profile.resolve("trusted.txt"), trusted);
                } catch (IOException ignored) { message("Identidade autorizada apenas nesta sessão."); }
                accepted.set(true);
            });
        } catch (Exception ignored) { return false; }
        return accepted.get();
    }

    private void attach(String name, String pin, int edge, boolean receiver, Invite invite, ControlChannel channel) {
        var holder = new AtomicReference<Peer>();
        var session = new InputSession(channel, packet -> {
            if (packet.type() == 0) return;
            synchronized (input) {
                if (active == holder.get()) input.receive(packet, receiver);
            }
        }, () -> SwingUtilities.invokeLater(() -> remove(holder.get())));
        String address = channel.remoteAddress();
        Invite verifiedInvite = invite == null ? null : invite.rememberVerified(address);
        var peer = new Peer(name, pin, address, edge, receiver, verifiedInvite, session);
        holder.set(peer);
        updatingSelection = true;
        computers.addItem(peer);
        updatingSelection = false;
        if (active == null) select(peer); else refresh();
        session.start();
        message(name + " conectado.");
    }

    private void remove(Peer peer) {
        updatingSelection = true;
        computers.removeItem(peer);
        updatingSelection = false;
        if (active == peer) select(computers.getItemCount() == 0 ? null : computers.getItemAt(0));
        else refresh();
        if (!closed) message(peer.name() + " desconectado.");
    }

    private void select(Peer peer) {
        synchronized (input) {
            input.controller(false, 0);
            active = peer;
            if (peer != null) input.controller(!peer.receiver(), peer.edge());
        }
        if (peer != null && !peer.receiver()) {
            settings.put("ReceiveMode", false);
            settings.put("LastInvite", peer.invite().encode());
            settings.put("Edge", peer.edge());
            saveSettings();
        }
        startSharing(peer);
        refresh();
    }

    private void disconnect() {
        reconnectWanted = false;
        connectionGeneration++;
        ServerSocket server = listener;
        listener = null;
        if (server != null) try { server.close(); } catch (IOException ignored) {}
        if (discovery != null) { discovery.close(); discovery = null; }
        closeSocket(pending.getAndSet(null));
        connecting = false;
        input.returnLocal();
        select(null);
        updatingSelection = true;
        for (int i = 0; i < computers.getItemCount(); i++) {
            InputSession session = computers.getItemAt(i).session();
            Thread.ofVirtual().start(session::close);
        }
        computers.removeAllItems();
        updatingSelection = false;
        ownInvite = null;
        receive.setEnabled(true);
        copy.setEnabled(false);
        save.setEnabled(false);
        refresh();
        message("Desconectado.");
    }

    private void reconnect() {
        if (!reconnectWanted || closed || connecting || listener != null || active != null) return;
        if (settings.enabled("ReceiveMode")) startReceiving();
        else if (Invite.parse(settings.get("LastInvite")).isPresent()) {
            invitation.setText(settings.get("LastInvite"));
            startConnecting();
        }
    }

    private void saveSettings() {
        try { settings.save(); }
        catch (IOException failure) { message("Não foi possível salvar as preferências."); }
    }

    private void refresh() {
        updatingSelection = true;
        computers.setSelectedItem(active);
        computers.setVisible(computers.getItemCount() > 1);
        connected.setText(active == null ? "Nenhum PC conectado" : computers.getItemCount() + " PC(s) conectado(s) · " + active.name());
        connect.setText(connecting ? "Conectando…" : active == null ? "Conectar" : "Conectar outro PC");
        connect.setEnabled(!connecting);
        updatingSelection = false;
    }

    private void message(String text) { SwingUtilities.invokeLater(() -> status.setText(text)); }
    private static java.awt.datatransfer.Clipboard clipboard() { return Toolkit.getDefaultToolkit().getSystemClipboard(); }
    private static void closeSocket(Socket socket) {
        if (socket != null) try { socket.close(); } catch (IOException ignored) {}
    }

    private void navigation(JPanel sidebar, String text, String page) {
        var navigation = button(text);
        navigation.setHorizontalAlignment(SwingConstants.LEFT);
        navigation.setMaximumSize(new Dimension(Integer.MAX_VALUE, 40));
        navigation.addActionListener(event -> ((CardLayout) pages.getLayout()).show(pages, page));
        sidebar.add(navigation);
        sidebar.add(Box.createVerticalStrut(6));
    }

    private static JPanel stack(Color background) {
        var panel = new JPanel();
        panel.setLayout(new BoxLayout(panel, BoxLayout.Y_AXIS));
        panel.setBackground(background);
        panel.setBorder(new EmptyBorder(16, 16, 16, 16));
        return panel;
    }

    private static JLabel label(String text, Color color, int size) {
        var label = new JLabel(text);
        label.setForeground(color);
        label.setFont(new Font("Segoe UI", size >= 20 ? Font.BOLD : Font.PLAIN, size));
        label.setBorder(new EmptyBorder(0, 0, 8, 0));
        return label;
    }

    private static JButton button(String text) {
        var button = new JButton(text);
        button.setForeground(TEXT);
        button.setBackground(new Color(29, 53, 46));
        button.setBorder(BorderFactory.createCompoundBorder(BorderFactory.createLineBorder(JADE.darker()),
                new EmptyBorder(8, 11, 8, 11)));
        return button;
    }

    private static JPanel row(JButton... buttons) {
        var row = new JPanel(new FlowLayout(FlowLayout.LEFT, 8, 8));
        row.setOpaque(false);
        row.setAlignmentX(Component.LEFT_ALIGNMENT);
        row.setMaximumSize(new Dimension(Integer.MAX_VALUE, 48));
        for (var button : buttons) row.add(button);
        return row;
    }
}
