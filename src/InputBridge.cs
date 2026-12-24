using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MouseDz {
sealed class InputBridge : IDisposable {
    readonly Action<Packet> send;
    readonly Action<string> status;
    readonly Native.HookProc mouseProc, keyProc;
    IntPtr mouseHook,keyHook;
    readonly object gate=new object();
    readonly Dictionary<int,bool> keys=new Dictionary<int,bool>();
    readonly HashSet<int> buttons=new HashSet<int>();
    public volatile bool Ready;
    public volatile bool BoundaryBlocked;
    public volatile bool FileDropAvailable;
    bool physicalLeftDown,suppressBoundaryUntilRelease;
    readonly DragReleaseLatch dragRelease=new DragReleaseLatch();
    public bool PhysicalLeftDown{get{lock(gate)return physicalLeftDown;}}
    public bool DragButtonHeld{get{lock(gate)return buttons.Contains(1);}}
    public bool IsSending{get{lock(gate)return sending;}}
    public bool IsReceiving{get{lock(gate)return receiving;}}
    public int DepartureEdge{get{lock(gate)return receiving?1-receiveEdge:Edge;}}
    public int Edge;
    public bool IsControlling {get{lock(gate)return sending||receiving;}}
    bool sending,receiving,controlHeld,altHeld;
    int receiveEdge;
    Point anchor,returnPoint;
    long entered;
    public InputBridge(Action<Packet> send,Action<string> status) {
        this.send=send;this.status=status;
        mouseProc=Mouse;keyProc=Keyboard;
        mouseHook=Native.SetWindowsHookEx(14,mouseProc,Native.GetModuleHandle(null),0);
        keyHook=Native.SetWindowsHookEx(13,keyProc,Native.GetModuleHandle(null),0);
        if(mouseHook==IntPtr.Zero || keyHook==IntPtr.Zero) {Dispose();throw new InvalidOperationException("Não foi possível ativar os controles de entrada.");}
    }
    IntPtr Mouse(int code,IntPtr wp,IntPtr lp) {
        if(code<0)return Native.CallNextHookEx(mouseHook,code,wp,lp);
        var data=(Native.MouseHook)Marshal.PtrToStructure(lp,typeof(Native.MouseHook));
        if((data.flags&1)!=0)return Native.CallNextHookEx(mouseHook,code,wp,lp);
        int message=wp.ToInt32();
        lock(gate) {
            if(message==0x201)physicalLeftDown=true;else if(message==0x202){physicalLeftDown=false;suppressBoundaryUntilRelease=false;}
            if(receiving) ReturnLocal();
            if(sending) {
                if(message==0x200) {
                    int dx=data.point.x-anchor.X,dy=data.point.y-anchor.Y;
                    if(dx!=0 || dy!=0){send(new Packet(1,Math.Max(-32767,Math.Min(32767,dx)),Math.Max(-32767,Math.Min(32767,dy)),0));Native.SetCursorPos(anchor.X,anchor.Y);}
                } else {
                    int button=0,down=0;
                    switch(message) {
                        case 0x201:button=1;down=1;break;case 0x202:button=1;break;
                        case 0x204:button=2;down=1;break;case 0x205:button=2;break;
                        case 0x207:button=3;down=1;break;case 0x208:button=3;break;
                        case 0x20B:case 0x20C:button=((data.mouseData>>16)&0xffff)==1 ? 4 : 5;down=message==0x20B ? 1 : 0;break;
                        case 0x20A:case 0x20E:send(new Packet(3,(short)(data.mouseData>>16),message==0x20E ? 1 : 0,0));break;
                    }
                    if(button==1&&down==0&&dragRelease.HoldRelease()){}
                    else if(button!=0)send(new Packet(2,button,down,0));
                }
                return new IntPtr(1);
            }
            if(Ready && !BoundaryBlocked && !suppressBoundaryUntilRelease && !(FileDropAvailable&&physicalLeftDown) && message==0x200) {
                Rectangle all=SystemInformation.VirtualScreen;
                if((Edge==0 && data.point.x>=all.Right-1) || (Edge==1 && data.point.x<=all.Left)) {
                    returnPoint=new Point(Edge==0 ? all.Right-8 : all.Left+8,data.point.y);
                    var bounds=Screen.FromPoint(returnPoint).Bounds;
                    anchor=new Point(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2);
                    sending=true;
                    send(new Packet(5,Edge,Math.Max(0,Math.Min(10000,(data.point.y-all.Top)*10000/Math.Max(1,all.Height-1))),1));
                    Native.SetCursorPos(anchor.X,anchor.Y);
                    status("Controlando o outro PC. Ctrl+Alt+F12 para voltar.");
                    return new IntPtr(1);
                }
            }
        }
        return Native.CallNextHookEx(mouseHook,code,wp,lp);
    }
    IntPtr Keyboard(int code,IntPtr wp,IntPtr lp) {
        if(code<0)return Native.CallNextHookEx(keyHook,code,wp,lp);
        var data=(Native.KeyHook)Marshal.PtrToStructure(lp,typeof(Native.KeyHook));
        if((data.flags&0x10)!=0)return Native.CallNextHookEx(keyHook,code,wp,lp);
        bool down=wp.ToInt32()==0x100 || wp.ToInt32()==0x104;
        lock(gate) {
            if(data.vk==17 || data.vk==162 || data.vk==163) controlHeld=down;
            if(data.vk==18 || data.vk==164 || data.vk==165) altHeld=down;
            if(down && data.vk==123 && controlHeld && altHeld) {
                ReturnLocal();return new IntPtr(1);
            }
            if(receiving) ReturnLocal();
            if(sending) {
                if(data.vk>=1 && data.vk<=254) send(new Packet(4,(int)data.vk,down ? 1 : 0,(data.flags&1)!=0 ? 1 : 0));
                return new IntPtr(1);
            }
        }
        return Native.CallNextHookEx(keyHook,code,wp,lp);
    }
    public void Receive(Packet p,bool server) {
        lock(gate) {
            if(p.Type==0)return;
            if(p.Type==6){Restore();return;}
            if(!server)throw new InvalidOperationException("O receptor não pode enviar comandos de controle.");
            if(p.Type==5) {
                Restore();receiving=true;receiveEdge=p.A;entered=Stopwatch.GetTimestamp();
                Rectangle all=SystemInformation.VirtualScreen;
                int x=p.A==0 ? all.Left+12 : all.Right-13;
                int y=all.Top+(int)((long)p.B*(all.Height-1)/10000);
                // Land on a physical monitor even with gaps in a multi-monitor layout.
                Rectangle screen=Screen.FromPoint(new Point(x,y)).Bounds;
                Native.SetCursorPos(Math.Max(screen.Left,Math.Min(screen.Right-1,x)),Math.Max(screen.Top,Math.Min(screen.Bottom-1,y)));
                status("Recebendo mouse e teclado. Ctrl+Alt+F12 para liberar.");return;
            }
            // Frames already in flight after return belong to the previous handoff.
            // TCP ordering keeps them before the next explicit enter (type 5).
            if(!receiving)return;
            switch(p.Type) {
                case 1:
                    Native.Point current;Native.GetCursorPos(out current);Rectangle area=SystemInformation.VirtualScreen;
                    if(!BoundaryBlocked&&!suppressBoundaryUntilRelease&&!(FileDropAvailable&&buttons.Contains(1))&&ShouldReturn(receiveEdge,area,current.x,p.A,(Stopwatch.GetTimestamp()-entered)*1000/Stopwatch.Frequency)) {ReturnLocal();return;}
                    Native.Move(p.A,p.B);break;
                case 2:if(p.B==1)buttons.Add(p.A);else{buttons.Remove(p.A);if(p.A==1)suppressBoundaryUntilRelease=false;}Native.Button(p.A,p.B==1);break;
                case 3:Native.Wheel(p.A,p.B==1);break;
                case 4:if(p.B==1)keys[p.A]=p.C==1;else keys.Remove(p.A);Native.Key(p.A,p.B==1,p.C==1);break;
            }
        }
    }
    internal static bool ShouldReturn(int edge,Rectangle area,int x,int dx,long elapsedMs) {
        return ((edge==0&&x<=area.Left+1&&dx<0)||(edge==1&&x>=area.Right-2&&dx>0));
    }
    public bool BeginFileDrag(int edge,int y){lock(gate){
        if(!Ready||!physicalLeftDown)return false;
        Rectangle all=SystemInformation.VirtualScreen;
        returnPoint=new Point(edge==0?all.Right-8:all.Left+8,all.Top+(int)((long)y*(all.Height-1)/10000));
        var bounds=Screen.FromPoint(returnPoint).Bounds;anchor=new Point(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2);
        sending=true;dragRelease.Begin();
        send(new Packet(5,edge,y,1));Native.SetCursorPos(anchor.X,anchor.Y);return true;
    }}
    public void FileDragRunning(){lock(gate){if(dragRelease.Running()&&sending)send(new Packet(2,1,0,0));}}
    public void BlockBoundaryUntilRelease(){lock(gate)suppressBoundaryUntilRelease=physicalLeftDown||buttons.Contains(1);}
    // OLE uses the authenticated logical button state, avoiding a synthetic click
    // on whichever destination window happens to be under the pointer.
    public void DragButton(bool down){lock(gate){if(down)buttons.Add(1);else{buttons.Remove(1);Native.Button(1,false);}}}
    public void ReturnLocal() {lock(gate){send(new Packet(6,0,0,0));Restore();}}
    void Restore() {
        bool wasSending=sending;sending=receiving=false;dragRelease.Reset();suppressBoundaryUntilRelease=false;
        foreach(var key in keys) { try {Native.Key(key.Key,false,key.Value);} catch(InvalidOperationException){} } keys.Clear();
        foreach(int b in buttons) { try {Native.Button(b,false);} catch(InvalidOperationException){} } buttons.Clear();
        if(wasSending)Native.SetCursorPos(returnPoint.X,returnPoint.Y);
        status("Controle local. Atravesse a borda para controlar o outro PC.");
    }
    public void Reset(){lock(gate){Ready=false;Restore();}}
    public void Dispose(){Reset();if(mouseHook!=IntPtr.Zero)Native.UnhookWindowsHookEx(mouseHook);if(keyHook!=IntPtr.Zero)Native.UnhookWindowsHookEx(keyHook);mouseHook=keyHook=IntPtr.Zero;}
}
static class Native {
    public delegate IntPtr HookProc(int n,IntPtr w,IntPtr l);
    [StructLayout(LayoutKind.Sequential)]public struct Point{public int x,y;}
    [StructLayout(LayoutKind.Sequential)]public struct MouseHook{public Point point;public uint mouseData,flags,time;public UIntPtr extra;}
    [StructLayout(LayoutKind.Sequential)]public struct KeyHook{public uint vk,scan,flags,time;public UIntPtr extra;}
    [StructLayout(LayoutKind.Sequential)]struct MouseInput{public int dx,dy;public uint data,flags,time;public UIntPtr extra;}
    [StructLayout(LayoutKind.Sequential)]struct KeyInput{public ushort vk,scan;public uint flags,time;public UIntPtr extra;}
    [StructLayout(LayoutKind.Explicit)]struct Union{[FieldOffset(0)]public MouseInput mouse;[FieldOffset(0)]public KeyInput key;}
    [StructLayout(LayoutKind.Sequential)]struct Input{public uint type;public Union value;}
    [DllImport("user32.dll",SetLastError=true)]public static extern IntPtr SetWindowsHookEx(int id,HookProc fn,IntPtr module,uint thread);
    [DllImport("user32.dll")]public static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")]public static extern IntPtr CallNextHookEx(IntPtr hook,int n,IntPtr w,IntPtr l);
    [DllImport("kernel32.dll",CharSet=CharSet.Auto)]public static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll")]public static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")]public static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")]public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll",SetLastError=true)]static extern uint SendInput(uint count,Input[] inputs,int size);
    [ThreadStatic] static Input[] inputBuffer;
    static readonly int inputSize=Marshal.SizeOf(typeof(Input));
    static void Send(Input value){if(inputBuffer==null)inputBuffer=new Input[1];inputBuffer[0]=value;if(SendInput(1,inputBuffer,inputSize)!=1)throw new InvalidOperationException("O Windows bloqueou a entrada. Teste em uma janela sem privilégios de administrador.");}
    static void Mouse(int x,int y,uint data,uint flags){var i=new Input();i.value.mouse=new MouseInput{dx=x,dy=y,data=data,flags=flags};Send(i);}
    public static void Move(int x,int y){Mouse(x,y,0,1);}
    public static void Wheel(int amount,bool horizontal){Mouse(0,0,unchecked((uint)amount),horizontal ? 0x1000u : 0x800u);}
    public static void Button(int button,bool down){uint flags=button==1 ? (down?2u:4u) : button==2 ? (down?8u:16u) : button==3 ? (down?32u:64u) : (down?128u:256u);Mouse(0,0,button>=4?(uint)(button-3):0,flags);}
    public static void Key(int vk,bool down,bool extended){var i=new Input{type=1};i.value.key=new KeyInput{vk=(ushort)vk,flags=(down?0u:2u)|(extended?1u:0u)};Send(i);}
    public static int InputSize(){return Marshal.SizeOf(typeof(Input));}
}
}
