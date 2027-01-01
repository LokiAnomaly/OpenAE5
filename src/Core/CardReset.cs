// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// "Reset card": stop the audio services, restart the card's PCI device, start the services again. This file holds
// the order of the steps (unit-tested); CardResetWindows.cs carries them out in an elevated copy of the exe.

using System.Collections.Generic;

namespace OpenAE5
{
    // Also the exit code of "OpenAE5.exe --reset-card". Starts above the app's other exit codes.
    enum ResetResult { Done = 0, NoDevice = 10, StopFailed = 11, RebootRequired = 12, DeviceFailed = 13, StartFailed = 14 }

    interface IResetSystem
    {
        string FindDevice();                            // PCI instance id, or null
        bool IsActive(string service);                  // false if stopped or not installed
        IList<string> ActiveDependents(string service);
        void Stop(string service);                      // returns once stopped, throws otherwise
        void Start(string service);                     // returns once running, throws otherwise
        int RestartDevice(string instanceId);           // pnputil's exit code
    }

    static class CardReset
    {
        // Stopped in this order and started again in reverse. Creative's two come first.
        static readonly string[] Services = { "CtxSvc32", "CTAudSvcService", "Audiosrv", "AudioEndpointBuilder" };

        public static ResetResult Run(IResetSystem system)
        {
            string device = system.FindDevice();
            if (device == null) return ResetResult.NoDevice;   // before anything is stopped

            List<string> stopped = new List<string>();
            ResetResult result = ResetResult.StopFailed;
            bool startFailed = false;
            try
            {
                foreach (string s in Services) StopTree(system, s, stopped);
                result = ResetResult.DeviceFailed;
                int code = system.RestartDevice(device);
                result = code == 0 ? ResetResult.Done : code == 3010 ? ResetResult.RebootRequired : ResetResult.DeviceFailed;
            }
            catch (System.Exception) { }   // `result` says which step it was
            finally
            {
                // Whatever happened, do not leave the PC without audio.
                for (int i = stopped.Count - 1; i >= 0; i--)
                {
                    try { system.Start(stopped[i]); }
                    catch (System.Exception) { startFailed = true; }
                }
            }
            return startFailed ? ResetResult.StartFailed : result;
        }

        // Windows refuses to stop a service while others depend on it, so those go first.
        static void StopTree(IResetSystem system, string service, List<string> stopped)
        {
            if (stopped.Contains(service) || !system.IsActive(service)) return;
            foreach (string d in system.ActiveDependents(service)) StopTree(system, d, stopped);
            stopped.Add(service);   // noted first: a stop that times out may still go through
            system.Stop(service);
        }
    }
}
