namespace Dezolati.Services
{
    /// <summary>Lístek se v telefonu změnil → překreslit widget na ploše (dosadí Android, jinde nic).</summary>
    public static class WidgetHook
    {
        public static Action? Refresh { get; set; }

        public static void Changed()
        {
            try { Refresh?.Invoke(); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Widget: {ex.Message}"); }
        }
    }
}
