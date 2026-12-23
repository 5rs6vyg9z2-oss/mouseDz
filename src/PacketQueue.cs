using System;
using System.Collections.Generic;
using System.Threading;
namespace MouseDz {
// Preserve every input event. The writer batches ready packets without a delay.
sealed class PacketQueue {
    readonly LinkedList<Packet> packets=new LinkedList<Packet>();
    readonly object gate=new object();
    readonly int capacity;
    bool closed;
    public PacketQueue(int capacity=256){this.capacity=capacity;}
    public bool Add(Packet p){lock(gate){
        if(closed)return false;
        // Returning control releases remote keys/buttons, so stale input is discarded.
        if(p.Type==6)packets.Clear();
        if(packets.Count>=capacity)return false;
        packets.AddLast(p);Monitor.Pulse(gate);return true;
    }}
    public bool Take(out Packet p,int timeout){lock(gate){
        if(packets.Count==0 && !closed && timeout>0)Monitor.Wait(gate,timeout);
        if(packets.Count==0){p=default(Packet);return false;}
        p=packets.First.Value;packets.RemoveFirst();return true;
    }}
    public void Close(){lock(gate){closed=true;packets.Clear();Monitor.PulseAll(gate);}}
}
}
