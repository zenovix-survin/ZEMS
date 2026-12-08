namespace BiometricSystem.Biometric.Application.Services
{
    public static class MonitoringDateHelper
    {
        private static readonly TimeZoneInfo IndiaTimeZone =
            TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows()
                    ? "India Standard Time"
                    : "Asia/Kolkata");

        public static (DateTime StartUtc, DateTime EndUtc)
            GetUtcDayRange(DateTime date)
        {
            var localStart = DateTime.SpecifyKind(
                date.Date,
                DateTimeKind.Unspecified);

            var localEnd = localStart.AddDays(1);

            return (
                TimeZoneInfo.ConvertTimeToUtc(
                    localStart, IndiaTimeZone),

                TimeZoneInfo.ConvertTimeToUtc(
                    localEnd, IndiaTimeZone)
            );
        }
    }
}