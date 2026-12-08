namespace BiometricSystem.Biometric.Application.Services
{
    public static class WindowsIdentityMatcher
    {
        public static bool IsMatch(string? registered, string? presented,string? deviceMachineName)
        {
            if (string.IsNullOrWhiteSpace(registered) || string.IsNullOrWhiteSpace(presented))
            {
                return false;
            }

            registered = registered.Trim();
            presented = presented.Trim();

            var registeredParts = registered.Split('\\');
            var presentedParts = presented.Split('\\');

            // Require a qualified Windows identity from AgentService.
            if (presentedParts.Length != 2 || presentedParts.Any(string.IsNullOrWhiteSpace))
            {
                return false;
            }

            if (registeredParts.Length == 2)
            {
                if (registeredParts.Any(string.IsNullOrWhiteSpace))
                    return false;

                return Same(registeredParts[0], presentedParts[0]) &&
                       Same(registeredParts[1], presentedParts[1]);
            }

            if (registeredParts.Length != 1 || string.IsNullOrWhiteSpace(deviceMachineName))
            {
                return false;
            }

            // A bare registered username matches only a local
            // Windows account belonging to this computer.
            return Same(deviceMachineName, presentedParts[0]) &&
                   Same(registeredParts[0], presentedParts[1]);
        }

        private static bool Same(string first, string second)
        {
            return string.Equals(
                first.Trim(),
                second.Trim(),
                StringComparison.OrdinalIgnoreCase);
        }
    }
}