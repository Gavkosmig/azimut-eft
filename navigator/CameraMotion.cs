using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace TarkovMinimap
{
    // One animation per viewport. Only painted transforms are interpolated.
    internal sealed class CameraMotion : IDisposable
    {
        private readonly Timer timer=new Timer {Interval=15};
        private readonly Stopwatch clock=new Stopwatch();
        private RectangleF start,goal;
        private MapData location;
        private Size size;
        private bool instant;
        private const double Duration=220;

        public CameraMotion(Control owner)
        {
            timer.Tick+=delegate {
                if(clock.Elapsed.TotalMilliseconds>=Duration) timer.Stop();
                owner.Invalidate();
            };
        }

        public RectangleF Sample(RectangleF next,MapData map,Size viewport,bool direct)
        {
            if(location!=map || size!=viewport || instant || direct)
            {
                location=map;size=viewport;
                goal=start=next;
                clock.Reset();timer.Stop();
            }
            else if(next!=goal)
            {
                start=Current();
                goal=next;
                clock.Restart();timer.Start();
            }
            instant=direct;
            return Current();
        }

        private RectangleF Current()
        {
            if(!clock.IsRunning) return goal;
            float t=(float)(clock.Elapsed.TotalMilliseconds/Duration);
            if(t>=1){timer.Stop();clock.Reset();return goal;}
            float k=t*t*(3-2*t);
            return new RectangleF(start.X+(goal.X-start.X)*k,start.Y+(goal.Y-start.Y)*k,
                start.Width+(goal.Width-start.Width)*k,start.Height+(goal.Height-start.Height)*k);
        }
        public void Dispose(){timer.Dispose();}
    }
}
