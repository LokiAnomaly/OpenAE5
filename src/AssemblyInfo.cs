// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

using System.Reflection;
using System.Runtime.CompilerServices;

[assembly: AssemblyTitle("OpenAE5")]
[assembly: AssemblyDescription("Control app for the Creative Sound BlasterX AE-5 / AE-5 Plus")]
[assembly: AssemblyCompany("OpenAE5 contributors")]
[assembly: AssemblyProduct("OpenAE5")]
[assembly: AssemblyCopyright("Copyright (C) 2026 OpenAE5 contributors")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]
[assembly: AssemblyInformationalVersion("1.0.1")]
// Let the profile-verification tests (tests\ProfileTests.cs, built as ProfileTests.exe) call
// internal helpers directly instead of reaching them through reflection.
[assembly: InternalsVisibleTo("ProfileTests")]
