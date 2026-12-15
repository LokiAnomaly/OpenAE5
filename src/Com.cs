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
        public const uint GraphicEq = 0x10000010;
    }

    // Device Control feature parameter ids
    static class DevParam
    {
        public const uint LineOutConfig = 0;       // 0 MultiChannel, 1 StereoDualHP, 2 MultiChannel Pseudo 7.1
        public const uint SelectOutput = 15;       // 1 = Speakers, 0 = Headphones (verified on AE-5 Plus)
        public const uint HpLoadSelect = 16;       // 0..4 (meaning of each value not yet mapped)
        public const uint DacFilterTypeSelect = 21;// 0..10 (meaning of each value not yet mapped)
    }

    // Graphic EQ feature parameter ids
    static class EqParam
    {
        public const uint Enable = 0;      // bool
        public const uint Preamp = 1;      // float dB, -12..12
        public const uint Band0 = 2;       // float dB, -24..24; bands 0..9 = ids 2..11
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
