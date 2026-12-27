using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace AwSwitch
{
    // A changed or unavailable Windows display path invalidates the last DDC read.
    // In this case even a rollback needs a new, explicit user request.
    internal sealed class DisplayInterrupted : InvalidOperationException
    {
        public DisplayInterrupted(string message) : base(message) { }
    }

    internal sealed class ReconnectGuard
    {
        private readonly Func<VideoSample> sample;
        private readonly Func<long> milliseconds;
        private readonly Action<int> pause;
        private int revision,stable;
        private int quiet=800;
        private const int Timeout=24000;
        internal ReconnectGuard() : this(VideoSample.Read,Clock(),Thread.Sleep) { }
        private static Func<long> Clock()
        {
            var clock=Stopwatch.StartNew();
            return ()=>clock.ElapsedMilliseconds;
        }
        internal ReconnectGuard(Func<VideoSample> snapshot,Func<long> clock,Action<int> sleep)
        {
            sample=snapshot; milliseconds=clock; pause=sleep;
        }
        public int Revision { get { return Volatile.Read(ref revision); } }
        public void Changed(int interval=800)
        {
            Volatile.Write(ref quiet,interval);
            Interlocked.Increment(ref revision);
        }
        public int WaitStable()
        {
            // In normal operation this is a no-op. No background polling.
            int seen=Revision;
            if (stable==seen) return seen;
            long started=milliseconds(),since=started,previous=started;
            string last=null;
            while (milliseconds()-started<Timeout) {
                var state=sample();
                long now=milliseconds();
                if (now-started>=Timeout) break;
                if (state.Paths.Count(p=>p.IsAW39)>1)
                    throw new DisplayInterrupted("More than one AW39 is active. No further changes sent.");
                var aw=state.Monitor;
                string signal=state.Error!=null || aw==null ? null :
                    aw.Summary()+" "+aw.DesktopWidth+"x"+aw.DesktopHeight+" "+state.Others;
                int next=Revision;
                // A slow call or a graphics stall is not a continuous run of good samples.
                if (next!=seen || signal==null || signal!=last || now-previous>900) {
                    seen=next;
                    last=signal;
                    since=now;
                } else if (now-since>=Volatile.Read(ref quiet)) {
                    stable=seen;
                    return seen;
                }
                previous=now;
                pause(200);
            }
            throw new DisplayInterrupted("Windows could not confirm a stable AW39 connection. Further changes stopped. Wait for the desktop, then refresh or use Full screen.");
        }
    }
}
