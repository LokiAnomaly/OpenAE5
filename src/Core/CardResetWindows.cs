// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// The Windows side of CardReset. Needs administrator rights.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace OpenAE5
{
    class WindowsResetSystem : IResetSystem
    {
        const uint Stopped = 1, Running = 4;
        const uint QueryStatus = 0x4, EnumerateDependents = 0x8, StartRight = 0x10, StopRight = 0x20;
        const int MoreData = 234, AlreadyRunning = 1056, DoesNotExist = 1060, CannotAcceptControl = 1061, NotActive = 1062;
        const int TimeoutMs = 30000;

        [StructLayout(LayoutKind.Sequential)]
        struct ServiceStatus { public uint Type, State, Accepted, ExitCode, SpecificExitCode, CheckPoint, WaitHint; }

        [StructLayout(LayoutKind.Sequential)]
        struct EnumStatus { public IntPtr Name, DisplayName; public ServiceStatus Status; }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenSCManagerW(string machine, string database, uint access);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenServiceW(IntPtr manager, string name, uint access);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool QueryServiceStatus(IntPtr service, out ServiceStatus status);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool ControlService(IntPtr service, uint control, out ServiceStatus status);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool StartServiceW(IntPtr service, int argc, IntPtr argv);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool EnumDependentServicesW(IntPtr service, uint state, IntPtr buffer, int size, out int needed, out int count);
        [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr handle);

        public string FindDevice() { return Hardware.PresentPciInstance(); }

        // Runs `op` on an open service. `missing` is returned if the service is not installed.
        static T With<T>(string name, uint access, T missing, Func<IntPtr, T> op)
        {
            IntPtr manager = OpenSCManagerW(null, null, 1);
            if (manager == IntPtr.Zero) throw new Win32Exception();
            try
            {
                IntPtr service = OpenServiceW(manager, name, access);
                if (service == IntPtr.Zero)
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == DoesNotExist) return missing;
                    throw new Win32Exception(error);
                }
                try { return op(service); }
                finally { CloseServiceHandle(service); }
            }
            finally { CloseServiceHandle(manager); }
        }

        static uint State(IntPtr service)
        {
            ServiceStatus status;
            if (!QueryServiceStatus(service, out status)) throw new Win32Exception();
            return status.State;
        }

        public bool IsActive(string name)
        {
            return With(name, QueryStatus, false, s => State(s) != Stopped);
        }

        public IList<string> ActiveDependents(string name)
        {
            return With<IList<string>>(name, EnumerateDependents, new List<string>(), delegate(IntPtr service)
            {
                List<string> names = new List<string>();
                int needed, count;
                if (EnumDependentServicesW(service, 1, IntPtr.Zero, 0, out needed, out count)) return names;
                int error = Marshal.GetLastWin32Error();
                if (error != MoreData) throw new Win32Exception(error);
                IntPtr buffer = Marshal.AllocHGlobal(needed);
                try
                {
                    if (!EnumDependentServicesW(service, 1, buffer, needed, out needed, out count)) throw new Win32Exception();
                    int size = Marshal.SizeOf<EnumStatus>();
                    for (int i = 0; i < count; i++)
                        names.Add(Marshal.PtrToStringUni(Marshal.PtrToStructure<EnumStatus>(buffer + i * size).Name));
                }
                finally { Marshal.FreeHGlobal(buffer); }
                return names;
            });
        }

        public void Stop(string name)
        {
            With(name, QueryStatus | StopRight, true, delegate(IntPtr service)
            {
                Stopwatch time = Stopwatch.StartNew();
                bool asked = false;
                while (State(service) != Stopped)
                {
                    if (!asked)
                    {
                        ServiceStatus status;
                        asked = ControlService(service, 1, out status);
                        int error = asked ? 0 : Marshal.GetLastWin32Error();
                        // A service that is still starting or already stopping refuses for a moment.
                        if (!asked && error != CannotAcceptControl && error != NotActive) throw new Win32Exception(error);
                    }
                    if (time.ElapsedMilliseconds > TimeoutMs) throw new System.TimeoutException(name + " did not stop");
                    Thread.Sleep(200);
                }
                return true;
            });
        }

        public void Start(string name)
        {
            With(name, QueryStatus | StartRight, true, delegate(IntPtr service)
            {
                Stopwatch time = Stopwatch.StartNew();
                bool asked = false;
                while (State(service) != Running)
                {
                    // Asked once the service is fully stopped, in case an earlier stop was still finishing.
                    if (!asked && State(service) == Stopped)
                    {
                        if (!StartServiceW(service, 0, IntPtr.Zero))
                        {
                            int error = Marshal.GetLastWin32Error();
                            if (error != AlreadyRunning) throw new Win32Exception(error);
                        }
                        asked = true;
                    }
                    if (time.ElapsedMilliseconds > TimeoutMs) throw new System.TimeoutException(name + " did not start");
                    Thread.Sleep(200);
                }
                return true;
            });
        }

        public int RestartDevice(string instanceId)
        {
            // This 32-bit process would be redirected to SysWOW64; pnputil is in the real System32.
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string folder = Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess ? "Sysnative" : "System32";
            ProcessStartInfo start = new ProcessStartInfo(Path.Combine(windows, folder, "pnputil.exe")) { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add("/restart-device");
            start.ArgumentList.Add(instanceId);
            using (Process p = Process.Start(start))
            {
                if (!p.WaitForExit(60000)) throw new System.TimeoutException("pnputil did not finish");
                return p.ExitCode;
            }
        }
    }
}
