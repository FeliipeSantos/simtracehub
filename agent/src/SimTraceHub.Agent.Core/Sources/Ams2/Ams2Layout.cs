using System.Runtime.InteropServices;

namespace SimTraceHub.Agent.Core.Sources.Ams2;

/// <summary>
/// Field-for-field mirror of the beginning of Automobilista 2's <c>SharedMemory.h</c> (SHARED_MEMORY_VERSION 14,
/// shipped with the game in Support\SharedMemory). Only used to compute offsets with Marshal.OffsetOf, so the
/// layout follows the C compiler's natural alignment exactly. Fields after mSequenceNumber are not needed.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Ams2ParticipantInfo
{
    [MarshalAs(UnmanagedType.I1)] public bool mIsActive;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)] public byte[] mName;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)] public float[] mWorldPosition;
    public float mCurrentLapDistance;
    public uint mRacePosition;
    public uint mLapsCompleted;
    public uint mCurrentLap;
    public int mCurrentSector;
}

[StructLayout(LayoutKind.Sequential)]
internal struct Ams2SharedMemory
{
    public uint mVersion;
    public uint mBuildVersionNumber;
    public uint mGameState;
    public uint mSessionState;
    public uint mRaceState;
    public int mViewedParticipantIndex;
    public int mNumParticipants;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)] public Ams2ParticipantInfo[] mParticipantInfo;
    public float mUnfilteredThrottle;
    public float mUnfilteredBrake;
    public float mUnfilteredSteering;
    public float mUnfilteredClutch;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)] public byte[] mCarName;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)] public byte[] mCarClassName;
    public uint mLapsInEvent;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)] public byte[] mTrackLocation;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)] public byte[] mTrackVariation;
    public float mTrackLength;
    public int mNumSectors;
    [MarshalAs(UnmanagedType.I1)] public bool mLapInvalidated;
    public float mBestLapTime;
    public float mLastLapTime;
    public float mCurrentTime;
    public float mSplitTimeAhead;
    public float mSplitTimeBehind;
    public float mSplitTime;
    public float mEventTimeRemaining;
    public float mPersonalFastestLapTime;
    public float mWorldFastestLapTime;
    public float mCurrentSector1Time;
    public float mCurrentSector2Time;
    public float mCurrentSector3Time;
    public float mFastestSector1Time;
    public float mFastestSector2Time;
    public float mFastestSector3Time;
    public float mPersonalFastestSector1Time;
    public float mPersonalFastestSector2Time;
    public float mPersonalFastestSector3Time;
    public float mWorldFastestSector1Time;
    public float mWorldFastestSector2Time;
    public float mWorldFastestSector3Time;
    public uint mHighestFlagColour;
    public uint mHighestFlagReason;
    public uint mPitMode;
    public uint mPitSchedule;
    public uint mCarFlags;
    public float mOilTempCelsius;
    public float mOilPressureKPa;
    public float mWaterTempCelsius;
    public float mWaterPressureKPa;
    public float mFuelPressureKPa;
    public float mFuelLevel;
    public float mFuelCapacity;
    public float mSpeed;
    public float mRpm;
    public float mMaxRPM;
    public float mBrake;
    public float mThrottle;
    public float mClutch;
    public float mSteering;
    public int mGear;
    public int mNumGears;
    public float mOdometerKM;
    [MarshalAs(UnmanagedType.I1)] public bool mAntiLockActive;
    public int mLastOpponentCollisionIndex;
    public float mLastOpponentCollisionMagnitude;
    [MarshalAs(UnmanagedType.I1)] public bool mBoostActive;
    public float mBoostAmount;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)] public float[] mOrientation;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)] public float[] mLocalVelocity;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)] public float[] mWorldVelocity;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)] public float[] mAngularVelocity;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)] public float[] mLocalAcceleration;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)] public float[] mWorldAcceleration;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)] public float[] mExtentsCentre;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public uint[] mTyreFlags;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public uint[] mTerrain;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] mTyreY;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] mTyreRPS;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] mTyreSlipSpeed;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] mTyreTemp;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] mTyreGrip;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] mTyreHeightAboveGround;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] mTyreLateralStiffness;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] mTyreWear;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] mBrakeDamage;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] mSuspensionDamage;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] mBrakeTempCelsius;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] mTyreTreadTemp;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] mTyreLayerTemp;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] mTyreCarcassTemp;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] mTyreRimTemp;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public float[] mTyreInternalAirTemp;
    public uint mCrashState;
    public float mAeroDamage;
    public float mEngineDamage;
    public float mAmbientTemperature;
    public float mTrackTemperature;
    public float mRainDensity;
    public float mWindSpeed;
    public float mWindDirectionX;
    public float mWindDirectionY;
    public float mCloudBrightness;
    public uint mSequenceNumber;
}

/// <summary>Byte offsets resolved once from the mirror structs.</summary>
internal static class Ams2Offsets
{
    public const string MappingName = "$pcars2$";
    // Fields used here exist unchanged since version 9; later versions only append fields at the end.
    public const uint MinSupportedVersion = 9;

    public const uint GameIngamePlaying = 2;

    private static int Of(string field) => (int)Marshal.OffsetOf<Ams2SharedMemory>(field);
    private static int P(string field) => (int)Marshal.OffsetOf<Ams2ParticipantInfo>(field);

    public static readonly int Version = Of(nameof(Ams2SharedMemory.mVersion));
    public static readonly int GameState = Of(nameof(Ams2SharedMemory.mGameState));
    public static readonly int SessionState = Of(nameof(Ams2SharedMemory.mSessionState));
    public static readonly int ViewedParticipantIndex = Of(nameof(Ams2SharedMemory.mViewedParticipantIndex));
    public static readonly int ParticipantInfo = Of(nameof(Ams2SharedMemory.mParticipantInfo));
    public static readonly int ParticipantSize = Marshal.SizeOf<Ams2ParticipantInfo>();
    public static readonly int PWorldPosition = P(nameof(Ams2ParticipantInfo.mWorldPosition));
    public static readonly int PLapDistance = P(nameof(Ams2ParticipantInfo.mCurrentLapDistance));
    public static readonly int PCurrentLap = P(nameof(Ams2ParticipantInfo.mCurrentLap));
    public static readonly int UnfilteredSteering = Of(nameof(Ams2SharedMemory.mUnfilteredSteering));
    public static readonly int CarName = Of(nameof(Ams2SharedMemory.mCarName));
    public static readonly int TrackLocation = Of(nameof(Ams2SharedMemory.mTrackLocation));
    public static readonly int TrackVariation = Of(nameof(Ams2SharedMemory.mTrackVariation));
    public static readonly int LapInvalidated = Of(nameof(Ams2SharedMemory.mLapInvalidated));
    public static readonly int LastLapTime = Of(nameof(Ams2SharedMemory.mLastLapTime));
    public static readonly int CurrentSector1Time = Of(nameof(Ams2SharedMemory.mCurrentSector1Time));
    public static readonly int Speed = Of(nameof(Ams2SharedMemory.mSpeed));
    public static readonly int Rpm = Of(nameof(Ams2SharedMemory.mRpm));
    public static readonly int Brake = Of(nameof(Ams2SharedMemory.mBrake));
    public static readonly int Throttle = Of(nameof(Ams2SharedMemory.mThrottle));
    public static readonly int Gear = Of(nameof(Ams2SharedMemory.mGear));
    public static readonly int TyreTemp = Of(nameof(Ams2SharedMemory.mTyreTemp));
    public static readonly int RainDensity = Of(nameof(Ams2SharedMemory.mRainDensity));
    public static readonly int AmbientTemperature = Of(nameof(Ams2SharedMemory.mAmbientTemperature));
    public static readonly int TrackTemperature = Of(nameof(Ams2SharedMemory.mTrackTemperature));
    public static readonly int HighestFlagColour = Of(nameof(Ams2SharedMemory.mHighestFlagColour));
    public static readonly int PitMode = Of(nameof(Ams2SharedMemory.mPitMode));
    public static readonly int FuelLevel = Of(nameof(Ams2SharedMemory.mFuelLevel));
    public static readonly int FuelCapacity = Of(nameof(Ams2SharedMemory.mFuelCapacity));
    public static readonly int AntiLockActive = Of(nameof(Ams2SharedMemory.mAntiLockActive));
    public static readonly int AngularVelocity = Of(nameof(Ams2SharedMemory.mAngularVelocity));
    public static readonly int LocalAcceleration = Of(nameof(Ams2SharedMemory.mLocalAcceleration));
    public static readonly int TyreRps = Of(nameof(Ams2SharedMemory.mTyreRPS));
    public static readonly int TyreWear = Of(nameof(Ams2SharedMemory.mTyreWear));
    public static readonly int BrakeTemp = Of(nameof(Ams2SharedMemory.mBrakeTempCelsius));
    /// <summary>After mSequenceNumber: mWheelLocalPositionY, mSuspensionTravel and mSuspensionVelocity (4 floats each).</summary>
    public static readonly int AirPressure = Of(nameof(Ams2SharedMemory.mSequenceNumber)) + 4 + 3 * 16;
    public static readonly int SequenceNumber = Of(nameof(Ams2SharedMemory.mSequenceNumber));
}
