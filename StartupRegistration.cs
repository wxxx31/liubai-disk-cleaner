using System;
using System.IO;
using System.Security;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DiskCleaner
{
    // The startup entry belongs to the current user. A failed registry write is
    // reported to the caller but never prevents the cleaner from running.
    internal static class StartupRegistration
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "留白";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    return key != null && key.GetValue(ValueName) != null;
                }
            }
            catch (SecurityException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
        }

        public static bool SetEnabled(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (key == null) return false;
                    if (!enabled)
                    {
                        key.DeleteValue(ValueName, false);
                        return true;
                    }
                    string executable = Application.ExecutablePath;
                    if (String.IsNullOrEmpty(executable) || !File.Exists(executable)) return false;
                    key.SetValue(ValueName, "\"" + executable + "\" --tray", RegistryValueKind.String);
                    return true;
                }
            }
            catch (SecurityException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
            catch (ArgumentException) { return false; }
        }
    }
}
