using System;

namespace DeepMine
{
    [Serializable]
    public sealed class WorkShiftSave
    {
        public int day, duration;
        public double elapsed;
        public ShiftLedgerData ledger;
    }

    public sealed partial class GameWorld
    {
        // One active second is one second of play, independent of the mine speed.
        // The short first day lets the first stock reach the monitor early.
        public const int FirstShiftSeconds = 60;
        public const int RegularShiftSeconds = 120;
        private int shiftDuration;
        private double shiftElapsed;
        public bool TimedShifts => shiftDuration > 0;
        public int ShiftDay { get; private set; } = 1;
        public int ShiftLength => ShiftDay == 1 ? FirstShiftSeconds : shiftDuration;
        public double ShiftRemaining => Math.Max(0, ShiftLength - shiftElapsed);
        public bool ShiftPending => ShiftLedger != null && ShiftLedger.closed;
        public bool OnShift => ShiftLedger != null && !ShiftLedger.closed;

        private void ResetShiftCalendar()
        {
            ShiftDay = 1;
            shiftElapsed = 0;
            RestoreShiftLedger(null);
        }

        public void EnableTimedShifts(int seconds = RegularShiftSeconds)
        {
            if (!ContinuousMining || TimedShifts) return;
            if (seconds < 1) throw new ArgumentOutOfRangeException(nameof(seconds));
            shiftDuration = seconds;
            ResetShiftCalendar();
        }

        public bool BeginWorkShift()
        {
            if (!TimedShifts || ShiftLedger != null || StagePhase != StagePhase.Hub) return false;
            shiftElapsed = 0;
            BeginShiftLedger();
            return true;
        }

        public void AdvanceShiftClock(double active)
        {
            if (!OnShift || Clock.Paused || !(active > 0) || double.IsInfinity(active)) return;
            shiftElapsed = Math.Min(ShiftLength, shiftElapsed + active);
            // A discovered well may be installed immediately on return, even on a short day.
            if (ShiftRemaining > 1e-7 && !CanInstallOilPipe) return;
            if (StagePhase == StagePhase.Running)
            {
                // Never discard a multi-frame terrain edit after its impact.
                if (Player.Job != null) return;
                // The bell is not an unloading point. Carry bags and keep every
                // crew route intact. A voluntary return still unloads normally.
                EnterOffice(StageEnd.Returned, unload: false);
            }
            CloseShiftLedger();
        }

        public void DismissShiftReport()
        {
            if (!ShiftPending) return;
            RestoreShiftLedger(null);
            ShiftDay++;
            shiftElapsed = 0;
        }

        internal WorkShiftSave CaptureWorkShift() => TimedShifts ? new WorkShiftSave {
            day = ShiftDay, duration = shiftDuration, elapsed = shiftElapsed, ledger = CaptureShiftLedger()
        } : null;

        internal void RestoreWorkShift(WorkShiftSave saved)
        {
            if (!ContinuousMining) return;
            ResetShiftCalendar();
            if (saved == null || saved.day < 1 || saved.duration < 1) return;
            shiftDuration = saved.duration;
            ShiftDay = saved.day;
            RestoreShiftLedger(saved.ledger);
            if (ShiftLedger != null && saved.elapsed > 0)
                shiftElapsed = Math.Min(ShiftLength, saved.elapsed);
        }
    }
}
