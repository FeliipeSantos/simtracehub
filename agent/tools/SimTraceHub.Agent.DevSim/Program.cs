using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using System.Net.Sockets;
using System.Text;
using SimTraceHub.Agent.Core.Sources.Ams2;
using SimTraceHub.Agent.Core.Sources.F1;
using SimTraceHub.Agent.Core.Sources.Gt7;

// Publishes SYNTHETIC telemetry in the AMS2 shared-memory or F1 25 UDP formats so the agent can be tested end to end
// on a PC without the games. Data is clearly labelled (track "DevSim Oval", car "DevSim Car").
//   SimTraceHubDevSim ams2 [laps] [lapSeconds]
//   SimTraceHubDevSim f1   [laps] [lapSeconds] [agent PC address, to play the role of a console]
//   SimTraceHubDevSim gt7  [laps] [lapSeconds] [radius in metres]   (plays the role of the console, on another machine)
// Run the agent with SIMTRACEHUB_DEVSIM=1 so it does not require the real game process.

var game = args.ElementAtOrDefault(0) ?? "ams2";
var laps = int.TryParse(args.ElementAtOrDefault(1), out var l) ? l : 3;
var lapSeconds = double.TryParse(args.ElementAtOrDefault(2), out var s) ? s : 30;
const int Hz = 60;
const float TrackLength = 2000f;

Console.WriteLine($"DevSim: {game}, {laps} laps of ~{lapSeconds}s at {Hz} Hz (synthetic data). Ctrl+C to stop.");
var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

if (game == "ams2") RunAms2();
else if (game == "f1") RunF1();
else if (game == "gt7") RunGt7();
else Console.WriteLine("Unknown game. Use: ams2 | f1 | gt7");

(float speed, float throttle, float brake, int gear, float rpm) Car(double f)
{
    var speed = (float)(140 + 90 * Math.Sin(f * Math.PI * 6));
    var throttle = (float)Math.Clamp(0.55 + 0.6 * Math.Sin(f * Math.PI * 6 + 0.4), 0, 1);
    var brake = (float)Math.Clamp(-0.9 * Math.Sin(f * Math.PI * 6 + 0.4), 0, 1);
    var gear = Math.Clamp((int)(speed / 45) + 1, 1, 6);
    return (speed, throttle, brake, gear, 3500 + speed * 28);
}

void RunAms2()
{
    using var mmf = MemoryMappedFile.CreateNew(Ams2Offsets.MappingName, 64 * 1024);
    using var view = mmf.CreateViewAccessor();
    uint seq = 0;
    void Str(int offset, string value)
    {
        var bytes = new byte[64];
        Encoding.ASCII.GetBytes(value).CopyTo(bytes, 0);
        view.WriteArray(offset, bytes, 0, 64);
    }

    view.Write(Ams2Offsets.Version, 14u);
    view.Write(Ams2Offsets.ViewedParticipantIndex, 0);
    view.Write(Ams2Offsets.SessionState, 1u); // practice
    Str(Ams2Offsets.TrackLocation, "DevSim Oval");
    Str(Ams2Offsets.TrackVariation, "Test");
    Str(Ams2Offsets.CarName, "DevSim Car");
    view.Write(Ams2Offsets.LastLapTime, -1f);
    var p = Ams2Offsets.ParticipantInfo;

    for (var lap = 1; lap <= laps && !cts.IsCancellationRequested; lap++)
    {
        var lapTime = lapSeconds + Random.Shared.NextDouble() * 1.5;
        var ticks = (int)(lapTime * Hz);
        view.Write(Ams2Offsets.LapInvalidated, (byte)(lap == 2 ? 1 : 0));
        for (var i = 0; i < ticks && !cts.IsCancellationRequested; i++)
        {
            var f = i / (double)ticks;
            var (speed, throttle, brake, gear, rpm) = Car(f);
            view.Write(Ams2Offsets.SequenceNumber, ++seq); // odd: writing
            view.Write(Ams2Offsets.GameState, Ams2Offsets.GameIngamePlaying);
            view.Write(p + Ams2Offsets.PCurrentLap, (uint)lap);
            view.Write(p + Ams2Offsets.PLapDistance, (float)(f * TrackLength));
            view.Write(p + Ams2Offsets.PWorldPosition, (float)(Math.Cos(f * 2 * Math.PI) * 300));
            view.Write(p + Ams2Offsets.PWorldPosition + 8, (float)(Math.Sin(f * 2 * Math.PI) * 200));
            view.Write(Ams2Offsets.Speed, speed / 3.6f);
            view.Write(Ams2Offsets.Throttle, throttle);
            view.Write(Ams2Offsets.Brake, brake);
            view.Write(Ams2Offsets.Gear, gear);
            view.Write(Ams2Offsets.Rpm, rpm);
            for (var t = 0; t < 4; t++) view.Write(Ams2Offsets.TyreTemp + t * 4, 80f + t);
            view.Write(Ams2Offsets.CurrentSector1Time, f > 1 / 3.0 ? (float)(lapTime / 3) : -1f);
            view.Write(Ams2Offsets.CurrentSector1Time + 4, f > 2 / 3.0 ? (float)(lapTime / 3) : -1f);
            view.Write(Ams2Offsets.SequenceNumber, ++seq); // even: consistent
            Thread.Sleep(1000 / Hz);
        }
        view.Write(Ams2Offsets.LastLapTime, (float)lapTime);
        Console.WriteLine($"Lap {lap}: {lapTime:0.000}s{(lap == 2 ? " (invalid)" : "")}");
    }

    view.Write(Ams2Offsets.GameState, 1u); // back to the menu
    view.Write(Ams2Offsets.SequenceNumber, seq += 2);
    Console.WriteLine("Session finished. Keeping the mapping open for 5 s…");
    Thread.Sleep(5000);
}

void RunF1()
{
    using var udp = new UdpClient();
    udp.Connect(args.ElementAtOrDefault(3) ?? "127.0.0.1", 20777);
    var uid = (ulong)Random.Shared.NextInt64();
    uint frame = 0;

    byte[] Header(byte packetId, int bodySize)
    {
        var b = new byte[F1Parser.HeaderSize + bodySize];
        BinaryPrimitives.WriteUInt16LittleEndian(b, 2025);
        b[2] = 25;
        b[6] = packetId;
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(7), uid);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(19), frame);
        b[27] = 0; // player car index
        b[28] = 255;
        return b;
    }

    var session = Header(F1Parser.PacketSession, 724);
    session[F1Parser.HeaderSize + 6] = 1;   // practice 1
    session[F1Parser.HeaderSize + 7] = 99;  // synthetic track id
    var participants = Header(F1Parser.PacketParticipants, 1 + 22 * F1Parser.ParticipantSize);
    participants[F1Parser.HeaderSize] = 1;
    participants[F1Parser.HeaderSize + 1 + 3] = 77; // synthetic team id

    var lastLapMs = 0u;
    for (var lap = 1; lap <= laps && !cts.IsCancellationRequested; lap++)
    {
        var lapTime = lapSeconds + Random.Shared.NextDouble() * 1.5;
        var ticks = (int)(lapTime * Hz);
        for (var i = 0; i < ticks && !cts.IsCancellationRequested; i++)
        {
            frame++;
            var f = i / (double)ticks;
            var (speed, throttle, brake, gear, rpm) = Car(f);
            if (i % 60 == 0)
            {
                udp.Send(session);
                udp.Send(participants);
            }

            var lapData = Header(F1Parser.PacketLapData, 22 * F1Parser.LapDataSize + 2);
            var d = lapData.AsSpan(F1Parser.HeaderSize);
            BinaryPrimitives.WriteUInt32LittleEndian(d, lastLapMs);
            BinaryPrimitives.WriteUInt32LittleEndian(d[4..], (uint)(f * lapTime * 1000));
            if (f > 1 / 3.0) BinaryPrimitives.WriteUInt16LittleEndian(d[8..], (ushort)(lapTime / 3 * 1000));
            if (f > 2 / 3.0) BinaryPrimitives.WriteUInt16LittleEndian(d[11..], (ushort)(lapTime / 3 * 1000));
            BinaryPrimitives.WriteSingleLittleEndian(d[20..], (float)(f * TrackLength));
            d[33] = (byte)lap;
            d[37] = (byte)(lap == 2 ? 1 : 0);
            udp.Send(lapData);

            var telemetry = Header(F1Parser.PacketCarTelemetry, 22 * F1Parser.TelemetryCarSize + 3);
            var t = telemetry.AsSpan(F1Parser.HeaderSize);
            BinaryPrimitives.WriteUInt16LittleEndian(t, (ushort)speed);
            BinaryPrimitives.WriteSingleLittleEndian(t[2..], throttle);
            BinaryPrimitives.WriteSingleLittleEndian(t[10..], brake);
            t[15] = (byte)gear;
            BinaryPrimitives.WriteUInt16LittleEndian(t[16..], (ushort)rpm);
            for (var w = 0; w < 4; w++) t[30 + w] = (byte)(85 + w);
            udp.Send(telemetry);
            Thread.Sleep(1000 / Hz);
        }
        lastLapMs = (uint)(lapTime * 1000);
        Console.WriteLine($"Lap {lap}: {lapTime:0.000}s{(lap == 2 ? " (invalid)" : "")}");
    }
    Console.WriteLine("Session finished (packets stop; the agent closes the session after a few seconds).");
}

void RunGt7()
{
    // Like the console: streams to whoever sent a heartbeat in the last few seconds.
    var radius = float.TryParse(args.ElementAtOrDefault(3), System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : 318f;
    using var udp = new UdpClient(33739);
    System.Net.IPEndPoint? client = null;
    var beatAt = DateTime.MinValue;
    void Poll()
    {
        try
        {
            while (udp.Available > 0)
            {
                System.Net.IPEndPoint? from = null;
                var data = udp.Receive(ref from);
                if (data.Length == 1) (client, beatAt) = (from, DateTime.UtcNow);
            }
        }
        catch (SocketException)
        {
        }
    }
    while (client is null && !cts.IsCancellationRequested)
    {
        Poll();
        Thread.Sleep(50);
    }
    Console.WriteLine($"Streaming to {client}");
    var id = 0;
    var lastLapMs = -1;
    for (var lap = 1; lap <= laps && !cts.IsCancellationRequested; lap++)
    {
        var ticks = (int)(lapSeconds * Hz);
        for (var i = 0; i < ticks && !cts.IsCancellationRequested; i++)
        {
            Poll();
            var f = i / (double)ticks;
            var (_, throttle, brake, gear, rpm) = Car(f);
            var d = new byte[Gt7Packet.Size];
            void F(int o, float v) => BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(o), v);
            BinaryPrimitives.WriteUInt32LittleEndian(d, 0x47375330);
            F(0x04, radius * (float)Math.Cos(f * 2 * Math.PI));
            F(0x0C, radius * (float)Math.Sin(f * 2 * Math.PI));
            F(0x3C, rpm);
            F(0x4C, (float)(2 * Math.PI * radius / lapSeconds));
            for (var w = 0; w < 4; w++) F(0x60 + w * 4, 70 + w);
            BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(0x40), Random.Shared.Next());
            BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(0x70), ++id);
            BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(0x74), (short)lap);
            BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(0x7C), lastLapMs);
            d[0x8E] = 1;
            "TTTT"u8.CopyTo(d.AsSpan(0x158));
            BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(0x78), lastLapMs);
            d[0x90] = (byte)(0xF0 | gear);
            d[0x91] = d[0x13C] = (byte)(throttle * 255);
            d[0x92] = (byte)(brake * 255);
            BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(0x124), 9999); // synthetic car code
            Gt7Packet.Crypt(d);
            if (DateTime.UtcNow - beatAt < TimeSpan.FromSeconds(10)) udp.Send(d, client);
            Thread.Sleep(1000 / Hz);
        }
        lastLapMs = (int)(lapSeconds * 1000) + lap;
    }
}
