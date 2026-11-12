using BiometricSystem.Biometric.Domain.Entities;

namespace BiometricSystem.Biometric.Application.Services
{
    public static class ShiftHelper
    {
        public static readonly TimeZoneInfo IstZone = TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "India Standard Time" : "Asia/Kolkata");

        public static DateTime ToIst(DateTime utcDateTime)
        {
            var utcTime = DateTime.SpecifyKind(utcDateTime, DateTimeKind.Utc);
            return TimeZoneInfo.ConvertTimeFromUtc(utcTime, IstZone);
        }

        public static DateTime ToUtc(DateTime istDateTime)
        {
            return TimeZoneInfo.ConvertTimeToUtc(istDateTime, IstZone);
        }

        public static bool IsOvernight(Shift? shift)
        {
            return shift != null && shift.EndTime < shift.StartTime;
        }

        /// <summary>
        /// Morning cutoff for an overnight shift.
        /// Punches on calendar day D before this cutoff belong to the overnight shift starting on day D - 1.
        /// Default is shift.EndTime + 4 hours (e.g. 03:00 + 4h = 07:00 AM).
        /// </summary>
        public static TimeOnly GetMorningCutoff(Shift shift)
        {
            var cutoff = shift.EndTime.AddHours(4);
            if (cutoff >= shift.StartTime && shift.StartTime > shift.EndTime)
            {
                var span = shift.StartTime.ToTimeSpan() - shift.EndTime.ToTimeSpan();
                cutoff = shift.EndTime.Add(TimeSpan.FromMinutes(span.TotalMinutes / 2));
            }
            return cutoff;
        }

        /// <summary>
        /// Determines the attendance date for a punch occurring at local IST time.
        /// If employee is working an overnight shift (e.g. 6 PM to 3 AM) and punches before morning cutoff (e.g. 12:30 AM),
        /// it belongs to the previous calendar date's shift.
        /// </summary>
        public static DateOnly GetAttendanceDate(DateTime istTime, Shift? shift)
        {
            var localDate = DateOnly.FromDateTime(istTime);
            if (IsOvernight(shift))
            {
                var cutoff = GetMorningCutoff(shift!);
                var time = TimeOnly.FromDateTime(istTime);
                if (time < cutoff)
                {
                    return localDate.AddDays(-1);
                }
            }
            return localDate;
        }

        /// <summary>
        /// Gets the local IST [start, end) time window for punches belonging to attendanceDate.
        /// For overnight shifts, window is [attendanceDate at morningCutoff, (attendanceDate + 1) at morningCutoff).
        /// </summary>
        public static (DateTime StartIst, DateTime EndIst) GetShiftPunchWindowIst(DateOnly attendanceDate, Shift? shift)
        {
            if (IsOvernight(shift))
            {
                var cutoff = GetMorningCutoff(shift!);
                var startIst = attendanceDate.ToDateTime(cutoff);
                var endIst = attendanceDate.AddDays(1).ToDateTime(cutoff);
                return (startIst, endIst);
            }
            else
            {
                var startIst = attendanceDate.ToDateTime(TimeOnly.MinValue);
                var endIst = attendanceDate.AddDays(1).ToDateTime(TimeOnly.MinValue);
                return (startIst, endIst);
            }
        }

        /// <summary>
        /// Gets the local IST DateTime when this shift ends.
        /// </summary>
        public static DateTime GetShiftEndLocal(DateOnly attendanceDate, Shift? shift)
        {
            var shiftDay = attendanceDate.ToDateTime(TimeOnly.MinValue);
            if (shift == null)
            {
                return shiftDay.AddHours(17); // default fallback 5 PM
            }

            var shiftEndLocal = shiftDay.Add(shift.EndTime.ToTimeSpan());
            if (IsOvernight(shift))
            {
                shiftEndLocal = shiftEndLocal.AddDays(1);
            }
            return shiftEndLocal;
        }
    }
}
