using System;
using System.ComponentModel;
using System.Threading;
using System.Windows.Forms;

namespace XrmToolBox.ToolLibrary.AppCode
{
    public static class RestartScheduler
    {
        private static int restartScheduled;

        public static bool IsRestartScheduled
        {
            get { return Interlocked.CompareExchange(ref restartScheduled, 0, 0) == 1; }
        }

        public static void ScheduleRestart(Form form)
        {
            ScheduleRestart(form, Application.Restart);
        }

        public static void ScheduleRestart(ISynchronizeInvoke target, Action restartAction)
        {
            if (restartAction == null)
            {
                throw new ArgumentNullException("restartAction");
            }

            if (Interlocked.CompareExchange(ref restartScheduled, 1, 0) != 0)
            {
                return;
            }

            var control = target as Control;
            if (target != null && (control == null || (control.IsHandleCreated && !control.IsDisposed)))
            {
                target.BeginInvoke(restartAction, null);
            }
            else
            {
                restartAction();
            }
        }

        internal static void ResetForTesting()
        {
            Interlocked.Exchange(ref restartScheduled, 0);
        }
    }
}
