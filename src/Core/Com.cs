// OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
// Copyright (C) 2026 OpenAE5 contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.

// COM declarations for the Creative "Sound Core" hardware-control interface (ISoundCore).
// Written from the interface layout only, so no Creative binaries are needed to build.
// Do not reorder members: the order IS the COM vtable layout.

using System;
using System.Runtime.InteropServices;

namespace OpenAE5.Com
{
    // CLSID of the 32-bit in-proc server (registered under WOW6432Node, CtxHdC32.dll).
    static class Clsid
    {
        public static readonly Guid HdaMgr = new Guid("3C0E7BA7-F9C3-460F-BCBE-FC91A06EF3F3");
    }

    static class Feature
    {
        public const uint DeviceControl = 0x01000001;
        public const uint ProcessingControl = 0x01000002;
        public const uint Cmss3d = 0x10000001;        // Surround
        public const uint DialogPlus = 0x10000002;
        public const uint SmartVolume = 0x10000004;
        public const uint Crystalizer = 0x10000008;
        public const uint GraphicEq = 0x10000010;
        public const uint XBass = 0x10000020;
        public const uint BassManagement = 0x10000040;   // bass redirection to the subwoofer
        public const uint EfxMaster = 0x60000001;
        public const uint SpeakerCalibrator = 0x10000100; // levels and delays per speaker, see Calibration.cs
        // Microphone ("VIP") effects
        public const uint VoiceFx = 0x20000001;
        public const uint NoiseReduction = 0x20000004;
        public const uint Aec = 0x20000008;           // acoustic echo cancellation
        public const uint MicSmartVolume = 0x20000010;
    }

    // EfxMasterControl feature
    static class EfxParam
    {
        public const uint ThxMaster = 2;   // bool: master switch for all DSP effects. Command's "Direct Mode" ON == 0.
        public const uint VipLastState = 4; // dword bitmask Command reads: 2 = Noise Reduction, 4 = AEC, 8 = Smart Volume
        public const uint VipMaster = 5;   // bool: microphone effects master (on while any mic effect is on)
        public const uint ScoutMode = 6;   // bool: Scout Mode master (untested)
    }

    // Microphone effect parameter ids (parameter 0 of each is its bool Enable, see FxParam.Enable)
    static class MicParam
    {
        public const uint Strength = 1;        // Noise Reduction, Mic Smart Volume: float 0..1
        public const uint AecDelay = 1;        // AEC: float ms, 0..11.66. Writing it fails with E_FAIL on the AE-5 Plus, so it is not used
        public const uint AecAutoDelay = 2;    // AEC: bool. Writing it fails with E_FAIL on the AE-5 Plus, so it is not used
        // VoiceFx floats (id: range)
        public const uint Formant1 = 1;        // 200..800 Hz
        public const uint Formant2 = 2;        // 800..1800 Hz
        public const uint Formant3 = 3;        // 1600..2750 Hz
        public const uint PitchMod = 4;        // 0.25..4
        public const uint EnvelopeMod = 5;     // 0.4..2
        public const uint PitchVariability = 6;// -1..5
        public const uint QuiverDepth = 7;     // 0..0.2
        public const uint ContourDepth = 8;    // 0..0.4
    }

    // Parameter 0 of every SBX effect is its bool Enable; the rest differ per effect.
    static class FxParam
    {
        public const uint Enable = 0;
        public const uint Strength = 1;      // float 0..1: Surround "Immersion Level", Crystalizer "Level",
                                             // X-Bass / Smart Volume / Dialog Plus "Strength"
        public const uint XBassFreq = 2;     // float Hz, 10..1000 (X-Bass crossover)
        public const uint SmartVolMode = 2;  // dword 0..2 (Smart Volume mode: 0 Normal, 1 Loud, 2 Night)
    }

    // Device Control feature parameter ids
    static class DevParam
    {
        public const uint LineOutConfig = 0;       // 0 MultiChannel, 1 StereoDualHP, 2 MultiChannel Pseudo 7.1
        public const uint SelectOutput = 15;       // 1 = Speakers, 0 = Headphones (verified on AE-5 Plus)
        public const uint RetainHpLoad = 17;       // bool: the card keeps the chosen headphone gain (AE-7 Control calls it "remember gain"); default on
        public const uint HpOutputSelect = 19;     // 0/1. AE-7 Control calls it "headphone virtualization on line-out"; has no working effect on the AE-5 Plus (tested), so the app does not offer it
        public const uint HpLoadSelect = 16;       // 0 Low (16-31 ohm), 1 Normal (32-149 ohm), 2 High (150-600 ohm); 3 and 4 do nothing and crash Command
        public const uint DacFilterTypeSelect = 21;// 0 Fast roll-off, 1 Slow roll-off, 2 Minimum phase; higher values unused
    }

    // Processing Control feature parameter ids (read-only so far; Command's Direct Mode changes them)
    static class ProcParam
    {
        public const uint SpeakerConfig = 0;
        public const uint PhysicalSpeakerConfig = 1;
        public const uint SizeSpeakerConfig = 2;
        public const uint EnumSpeakerConfig = 3;   // variable-size list of the layouts the card accepts (item i: index, value)
    }

    // Bass Management feature parameter ids (only readable while the layout has a subwoofer)
    static class BassParam
    {
        public const uint Enable = 0;          // bool: bass redirection
        public const uint Crossover = 1;       // float Hz, 10..1000
        public const uint SubwooferBoost = 6;  // bool: Command's subwoofer gain
    }

    // Graphic EQ feature parameter ids
    static class EqParam
    {
        public const uint Enable = 0;      // bool
        public const uint Preamp = 1;      // float dB, -12..12
        public const uint Band0 = 2;       // float dB; card range is -24..24 but Command clamps at +-12, so the UI does too. Bands 0..9 = ids 2..11
        public const int BandCount = 10;
    }

    static class ParamType
    {
        public const int Float = 0, Bool = 1, Dword = 2, LongInt = 3, Select = 4, VarSize = 5;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct StInfo
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 260)]
        public ushort[] endpointId;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct StHardwareInfo
    {
        public int infoType;          // 0 = endpoint id, 1 = adapter id
        public StInfo info;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct StContextInfo
    {
        public int contextId;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] szDescription;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct StFeatureInfo
    {
        public uint featureId;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] szDescription;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[] szVersion;
    }

    // Identifies one parameter: (param id, feature id, context id)
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct StParam
    {
        public uint paramId;
        public uint featureId;
        public int contextId;
    }

    // 4-byte union in the original: read as float / bool / dword / long according to paramType
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct StParamValue
    {
        public int paramType;
        public uint raw;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct StParamInfo
    {
        public StParam paramId;
        public int paramType;
        public uint paramDataSize;
        public StParamValue minVal;
        public StParamValue maxVal;
        public StParamValue stepSize;
        public StParamValue defaultVal;
        public uint paramAttrib;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] szDescription;
    }

    // Only the union members we use are declared; Size keeps the native size (660 bytes).
    [StructLayout(LayoutKind.Explicit, Pack = 4, Size = 660)]
    struct UtParamData
    {
        [FieldOffset(0)] public int index;      // enum item: index  (EnumMultiplexOutputsData)
        [FieldOffset(4)] public uint dwItem;    // enum item: value
        [FieldOffset(0)] public uint ulongData;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct StParamData
    {
        public UtParamData paramData;
        public int paramDataType;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct ParamDataPtr
    {
        public uint paramSize;
        public IntPtr paramData;
    }

    [ComImport]
    [Guid("6111E7C4-3EA4-47ED-B074-C638875282C4")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISoundCore
    {
        void BindHardware([In] ref StHardwareInfo hardwareInfo);
        void EnumContexts(uint index, out StContextInfo contextInfo);
        void GetContextInfo(int contextId, out StContextInfo contextInfo);
        void GetContext(out int contextId);
        void SetContext(int contextId, int restoreState);
        void EnumFeatures(int contextId, uint index, out StFeatureInfo featureInfo);
        void GetFeatureInfo(int contextId, uint featureId, out StFeatureInfo featureInfo);
        void EnumParams(int contextId, uint index, uint featureId, out StParamInfo paramInfo);
        void GetParamInfo(StParam param, out StParamInfo paramInfo);
        void GetParamValue(StParam param, out StParamValue paramValue);
        void SetParamValue(StParam param, StParamValue paramValue);
        void GetParamValueEx(StParam param, ref uint paramSize, ref StParamData paramData);
        void SetParamValueEx(StParam param, uint paramSize, ref StParamData paramData);
        void ValidateParamValue(StParam param, StParamValue paramValue);
        void ValidateParamValueEx(StParam param, uint paramSize, ref StParamData paramData);
        void GetParamValueEx_unsafe(StParam param, ref ParamDataPtr paramData);
        void SetParamValueEx_unsafe(StParam param, ref ParamDataPtr paramData);
        void ValidateParamValueEx_unsafe(StParam param, ref ParamDataPtr paramData);
    }
}
