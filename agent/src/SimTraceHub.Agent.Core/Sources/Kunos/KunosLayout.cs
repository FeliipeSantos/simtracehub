using System.Runtime.InteropServices;

namespace SimTraceHub.Agent.Core.Sources.Kunos;

// Mirrors of the Kunos shared memory pages (Assetto Corsa and Assetto Corsa Competizione), Pack = 4, wchar_t = UTF-16.
// Source: Kunos shared memory documentation and the sim_info.py shipped with Assetto Corsa. Only the leading fields
// needed by the agent are mirrored; Marshal.OffsetOf resolves their offsets.

[StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
internal struct KunosPhysics
{
    public int packetId;
    public float gas;
    public float brake;
    public float fuel;
    public int gear;
    public int rpms;
    public float steerAngle;
    public float speedKmh;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)] public float[] velocity;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)] public float[] accG;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] wheelSlip;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] wheelLoad;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] wheelsPressure;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] wheelAngularSpeed;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] tyreWear;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] tyreDirtyLevel;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] tyreCoreTemperature;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] camberRAD;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] suspensionTravel;
    public float drs;
    public float tc;
    public float heading;
    public float pitch;
    public float roll;
    public float cgHeight;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 5)] public float[] carDamage;
    public int numberOfTyresOut;
    public int pitLimiterOn;
    public float abs;
    public float kersCharge;
    public float kersInput;
    public int autoShifterOn;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)] public float[] rideHeight;
    public float turboBoost;
    public float ballast;
    public float airDensity;
    public float airTemp;
    public float roadTemp;
}

/// <summary>Graphics page fields common to AC and ACC (identical up to normalizedCarPosition).</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
internal struct KunosGraphicsCommon
{
    public int packetId;
    public int status;
    public int session;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 15)] public string currentTime;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 15)] public string lastTime;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 15)] public string bestTime;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 15)] public string split;
    public int completedLaps;
    public int position;
    public int iCurrentTime;
    public int iLastTime;
    public int iBestTime;
    public float sessionTimeLeft;
    public float distanceTraveled;
    public int isInPit;
    public int currentSectorIndex;
    public int lastSectorTime;
    public int numberOfLaps;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 33)] public string tyreCompound;
    public float replayTimeMultiplier;
    public float normalizedCarPosition;
    // --- Assetto Corsa: float carCoordinates[3] follows here.
    // --- ACC: int activeCars; float carCoordinates[60][3]; int carID[60]; int playerCarID; ... (see AccGraphics)
}

/// <summary>ACC graphics page up to the rain forecast (SharedFileOut.h, ACC 1.8+).</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
internal struct AccGraphics
{
    public KunosGraphicsCommon common;
    public int activeCars;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 180)] public float[] carCoordinates;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 60)] public int[] carID;
    public int playerCarID;
    public float penaltyTime;
    public int flag;
    public int penalty;
    public int idealLineOn;
    public int isInPitLane;
    public float surfaceGrip;
    public int mandatoryPitDone;
    public float windSpeed;
    public float windDirection;
    public int isSetupMenuVisible;
    public int mainDisplayIndex;
    public int secondaryDisplayIndex;
    public int TC;
    public int TCCut;
    public int EngineMap;
    public int ABS;
    public float fuelXLap;
    public int rainLights;
    public int flashingLights;
    public int lightsStage;
    public float exhaustTemperature;
    public int wiperLV;
    public int driverStintTotalTimeLeft;
    public int driverStintTimeLeft;
    public int rainTyres;
    public int sessionIndex;
    public float usedFuel;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 15)] public string deltaLapTime;
    public int iDeltaLapTime;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 15)] public string estimatedLapTime;
    public int iEstimatedLapTime;
    public int isDeltaPositive;
    public int iSplit;
    public int isValidLap;
    public float fuelEstimatedLaps;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 33)] public string trackStatus;
    public int missingMandatoryPits;
    public float Clock;
    public int directionLightsLeft;
    public int directionLightsRight;
    public int GlobalYellow;
    public int GlobalYellow1;
    public int GlobalYellow2;
    public int GlobalYellow3;
    public int GlobalWhite;
    public int GlobalGreen;
    public int GlobalChequered;
    public int GlobalRed;
    public int mfdTyreSet;
    public float mfdFuelToAdd;
    public float mfdTyrePressureLF;
    public float mfdTyrePressureRF;
    public float mfdTyrePressureLR;
    public float mfdTyrePressureRR;
    /// <summary>ACC_TRACK_GRIP_STATUS: 0 green, 1 fast, 2 optimum, 3 greasy, 4 damp, 5 wet, 6 flooded.</summary>
    public int trackGripStatus;
    /// <summary>ACC_RAIN_INTENSITY: 0 none, 1 drizzle, 2 light, 3 medium, 4 heavy, 5 thunderstorm.</summary>
    public int rainIntensity;
}

[StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
internal struct KunosStatic
{
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 15)] public string smVersion;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 15)] public string acVersion;
    public int numberOfSessions;
    public int numCars;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 33)] public string carModel;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 33)] public string track;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 33)] public string playerName;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 33)] public string playerSurname;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 33)] public string playerNick;
    public int sectorCount;
    public float maxTorque;
    public float maxPower;
    public int maxRpm;
    public float maxFuel;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] suspensionMaxTravel;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] tyreRadius;
    public float maxTurboBoost; // a single float in the official header (an array here shifted trackSPlineLength)
    public float deprecated1;
    public float deprecated2;
    public int penaltiesEnabled;
    public float aidFuelRate;
    public float aidTireRate;
    public float aidMechanicalDamage;
    public int aidAllowTyreBlankets;
    public float aidStability;
    public int aidAutoClutch;
    public int aidAutoBlip;
    public int hasDRS;
    public int hasERS;
    public int hasKERS;
    public float kersMaxJ;
    public int engineBrakeSettingsCount;
    public int ersPowerControllerCount;
    public float trackSPlineLength;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 33)] public string trackConfiguration;
}

internal static class KunosOffsets
{
    public const string Physics = "Local\\acpmf_physics";
    public const string Graphics = "Local\\acpmf_graphics";
    public const string Static = "Local\\acpmf_static";

    public const int StatusLive = 2;

    private static int Ph(string f) => (int)Marshal.OffsetOf<KunosPhysics>(f);
    private static int G(string f) => (int)Marshal.OffsetOf<KunosGraphicsCommon>(f);
    private static int A(string f) => (int)Marshal.OffsetOf<AccGraphics>(f);
    private static int S(string f) => (int)Marshal.OffsetOf<KunosStatic>(f);

    public static readonly int PPacketId = Ph(nameof(KunosPhysics.packetId));
    public static readonly int PGas = Ph(nameof(KunosPhysics.gas));
    public static readonly int PBrake = Ph(nameof(KunosPhysics.brake));
    public static readonly int PGear = Ph(nameof(KunosPhysics.gear));
    public static readonly int PRpm = Ph(nameof(KunosPhysics.rpms));
    public static readonly int PSteerAngle = Ph(nameof(KunosPhysics.steerAngle));
    public static readonly int PSpeedKmh = Ph(nameof(KunosPhysics.speedKmh));
    public static readonly int PTyreCoreTemp = Ph(nameof(KunosPhysics.tyreCoreTemperature));
    public static readonly int PTyresOut = Ph(nameof(KunosPhysics.numberOfTyresOut));
    public static readonly int PFuel = Ph(nameof(KunosPhysics.fuel));
    public static readonly int PAccG = Ph(nameof(KunosPhysics.accG));
    public static readonly int PPressure = Ph(nameof(KunosPhysics.wheelsPressure));
    public static readonly int PWheelSpeed = Ph(nameof(KunosPhysics.wheelAngularSpeed));
    public static readonly int PTyreWear = Ph(nameof(KunosPhysics.tyreWear));
    public static readonly int PTc = Ph(nameof(KunosPhysics.tc));
    public static readonly int PAbs = Ph(nameof(KunosPhysics.abs));
    /// <summary>localAngularVel[3] follows roadTemp: pitch, yaw, roll.</summary>
    public static readonly int PLocalAngularVelocity = Ph(nameof(KunosPhysics.roadTemp)) + 4;
    /// <summary>
    /// After localAngularVel: finalFF, performanceMeter, engineBrake, ersRecoveryLevel, ersPowerLevel, ersHeatCharging,
    /// ersIsCharging, kersCurrentKJ, drsAvailable, drsEnabled.
    /// </summary>
    public static readonly int PBrakeTemp = Ph(nameof(KunosPhysics.roadTemp)) + 4 + 12 + 10 * 4;
    public static readonly int PAirTemp = Ph(nameof(KunosPhysics.airTemp));
    public static readonly int PRoadTemp = Ph(nameof(KunosPhysics.roadTemp));

    public static readonly int GStatus = G(nameof(KunosGraphicsCommon.status));
    public static readonly int GSession = G(nameof(KunosGraphicsCommon.session));
    public static readonly int GCompletedLaps = G(nameof(KunosGraphicsCommon.completedLaps));
    public static readonly int GILastTime = G(nameof(KunosGraphicsCommon.iLastTime));
    public static readonly int GICurrentTime = G(nameof(KunosGraphicsCommon.iCurrentTime));
    public static readonly int GCurrentSectorIndex = G(nameof(KunosGraphicsCommon.currentSectorIndex));
    public static readonly int GLastSectorTime = G(nameof(KunosGraphicsCommon.lastSectorTime));
    public static readonly int GIsInPit = G(nameof(KunosGraphicsCommon.isInPit));
    public static readonly int GTyreCompound = G(nameof(KunosGraphicsCommon.tyreCompound));
    public static readonly int GNormalizedPosition = G(nameof(KunosGraphicsCommon.normalizedCarPosition));
    /// <summary>Assetto Corsa: player coordinates directly after normalizedCarPosition.</summary>
    public static readonly int AcCarCoordinates = GNormalizedPosition + 4;

    /// <summary>Assetto Corsa: coordinates (12 bytes), penalty time, flag, ideal line, pit lane.</summary>
    public static readonly int AcFlag = AcCarCoordinates + 16;
    public static readonly int AcIsInPitLane = AcCarCoordinates + 24;

    public static readonly int AccFlag = A(nameof(AccGraphics.flag));
    public static readonly int AccIsInPitLane = A(nameof(AccGraphics.isInPitLane));
    public static readonly int AccCarCoordinates = A(nameof(AccGraphics.carCoordinates));
    public static readonly int AccCarId = A(nameof(AccGraphics.carID));
    public static readonly int AccPlayerCarId = A(nameof(AccGraphics.playerCarID));
    public static readonly int AccIsValidLap = A(nameof(AccGraphics.isValidLap));
    public static readonly int AccActiveCars = A(nameof(AccGraphics.activeCars));
    public static readonly int AccTrackGripStatus = A(nameof(AccGraphics.trackGripStatus));
    public static readonly int AccRainIntensity = A(nameof(AccGraphics.rainIntensity));

    public static readonly int SAcVersion = S(nameof(KunosStatic.acVersion));
    public static readonly int SCarModel = S(nameof(KunosStatic.carModel));
    public static readonly int STrack = S(nameof(KunosStatic.track));
    public static readonly int SSectorCount = S(nameof(KunosStatic.sectorCount));
    public static readonly int STrackLength = S(nameof(KunosStatic.trackSPlineLength));
    public static readonly int STrackConfiguration = S(nameof(KunosStatic.trackConfiguration));
}
