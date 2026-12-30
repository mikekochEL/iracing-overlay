using IRSDKSharper;

namespace RaceOverlay;

internal sealed record CarTiming(int Index, string Number, string Name, string License, int Rating, string Class,
    int Position, int Lap, bool Pit, double Progress, double EstimatedPosition, double ReferenceLap,
    double Last, double Best, double[] History, double?[] Sectors);

internal sealed record TimingFrame(string Track, string Session, int Player, int Incidents, double TimeLeft, CarTiming[] Cars)
{
    public CarTiming? Own => Cars.FirstOrDefault(car => car.Index == Player);

    public double? Gap(CarTiming car)
    {
        if (car.Index == Player) return 0;
        var own = Own;
        if (own is null || own.Progress < 0 || car.Progress < 0) return null;
        var lap = own.ReferenceLap > 0 ? own.ReferenceLap : own.Best;
        if (lap <= 0) return null;

        double Fraction(CarTiming row) => row.ReferenceLap > 0 && row.EstimatedPosition >= 0
            ? row.EstimatedPosition / row.ReferenceLap : row.Progress;

        var delta = Fraction(car) - Fraction(own);
        return (delta - Math.Round(delta)) * lap;
    }

    public static TimingFrame Demo { get; } = new("Homestead Oval", "Practice", 0, 2, 478,
        Enumerable.Range(0, 9).Select(index => new CarTiming(index,
            new[] { "00", "21", "8", "43", "16", "28", "7", "55", "31" }[index],
            new[] { "Your car", "Avery Cole", "Sam Rivera", "Jamie Park", "Casey Brooks", "Drew Hall", "Alex Morgan", "Jordan Lee", "Riley Bell" }[index],
            "B 2.73", 1653 + index * 87, "Class B", 9 + index, 28, index == 8,
            .49 + (index % 2 == 0 ? -1 : 1) * index * .022, -1, 33, 33.6 + index * .083,
            32.8 + index * .042, Enumerable.Range(0, 8).Select(n => 33.2 + n * .015 + index * .096).ToArray(),
            [16.4 + index * .07, 16.7 + index * .02])).ToArray());
}

internal sealed class TimingFeed : IDisposable
{
    private readonly IRacingSdk sdk = new();
    private readonly Dictionary<int, CarHistory> histories = [];
    private TimingFrame? frame;
    private string? error;
    private (int Event, int Subsession, int Segment) session;
    private double lastTime = -1;

    public TimingFrame? Latest => Volatile.Read(ref frame);
    public string? Error => Volatile.Read(ref error);

    public TimingFeed()
    {
        sdk.OnTelemetryData += Read;
        sdk.OnDisconnected += Reset;
        sdk.OnException += exception => Volatile.Write(ref error, exception.Message);
        sdk.Start();
    }

    public void Dispose() => sdk.Stop();

    private void Reset()
    {
        histories.Clear();
        lastTime = -1;
        Volatile.Write(ref frame, null);
    }

    private void Read()
    {
        var data = sdk.Data;
        var info = data.SessionInfo;
        var drivers = info?.DriverInfo?.Drivers;
        if (drivers is null || info?.WeekendInfo is null) return;

        int Int(string name, int index = 0) =>
            Available(name, index) ? data.GetInt(name, index) : -1;
        double Float(string name, int index = 0) =>
            Available(name, index) ? data.GetFloat(name, index) : -1;
        bool Available(string name, int index) =>
            data.TelemetryDataProperties.TryGetValue(name, out var field) && index >= 0 && index < field.Count;

        var time = data.GetDouble("SessionTime");
        var segment = Int("SessionNum");
        var key = (info.WeekendInfo.SessionID, info.WeekendInfo.SubSessionID, segment);
        if (session != key || time < lastTime - .1)
        {
            histories.Clear();
            session = key;
        }
        lastTime = time;

        var sectors = info.SplitTimeInfo?.Sectors?.Select(sector => (double)sector.SectorStartPct)
            .Where(start => start > 0 && start < 1).Distinct().Order().Prepend(0.0).ToArray() ?? [0.0];
        var cars = new List<CarTiming>();
        foreach (var driver in drivers)
        {
            var index = driver.CarIdx;
            if (driver.CarIsPaceCar != 0 || driver.IsSpectator != 0 || !Available("CarIdxLapDistPct", index)) continue;

            var lap = Int("CarIdxLap", index);
            var completed = Int("CarIdxLapCompleted", index);
            var last = Float("CarIdxLastLapTime", index);
            var progress = Float("CarIdxLapDistPct", index);
            var pit = Available("CarIdxOnPitRoad", index) && data.GetBool("CarIdxOnPitRoad", index);
            if (!histories.TryGetValue(index, out var history) ||
                history.Identity != (driver.TeamID > 0 ? -driver.TeamID : driver.UserID, driver.CarNumber) ||
                history.Sectors.Length != sectors.Length)
            {
                history = new CarHistory((driver.TeamID > 0 ? -driver.TeamID : driver.UserID, driver.CarNumber), sectors.Length);
                histories[index] = history;
            }
            history.Update(completed, last, lap, progress, time, pit, sectors);

            cars.Add(new CarTiming(index, driver.CarNumber ?? "", driver.UserName ?? "Unknown",
                driver.LicString ?? "", driver.IRating, driver.CarClassShortName ?? "",
                Int("CarIdxPosition", index), lap, pit, progress, Float("CarIdxEstTime", index),
                driver.CarClassEstLapTime, last, Float("CarIdxBestLapTime", index), history.Laps, history.Sectors));
        }
        var name = info.SessionInfo?.Sessions?.FirstOrDefault(item => item.SessionNum == segment)?.SessionType;
        var player = Int("PlayerCarIdx");
        Volatile.Write(ref error, null);
        Volatile.Write(ref frame, new TimingFrame(info.WeekendInfo.TrackDisplayShortName ?? "iRacing",
            name ?? "Session", player >= 0 ? player : info.DriverInfo!.DriverCarIdx, Int("PlayerCarMyIncidentCount"),
            data.GetDouble("SessionTimeRemain"), cars.ToArray()));
    }

    private sealed class CarHistory((int, string?) identity, int sectorCount)
    {
        private int previousCompleted = -1;
        private int recordedLap = -1;
        private double previousTime = -1;
        private double previousProgress = -1;
        private double priorLast;
        private double pendingSince = -1;
        private int crossingIndex = -1;
        private double crossingTime;
        public (int, string?) Identity { get; } = identity;
        public double[] Laps { get; private set; } = [];
        public double?[] Sectors { get; private set; } = new double?[sectorCount];

        public void Update(int completed, double last, int lap, double progress, double time, bool pit, double[] boundaries)
        {
            if (completed >= 0 && completed != previousCompleted)
            {
                // A newly connected car can report the most recent completed lap.
                pendingSince = completed > 0 && completed > recordedLap ? time : -1;
                previousCompleted = completed;
            }
            if (pendingSince >= 0 && last > 0 && (last != priorLast || time - pendingSince >= 1.2))
            {
                Laps = Laps.Append(last).TakeLast(20).ToArray();
                recordedLap = completed;
                pendingSince = -1;
            }
            if (completed < 0) pendingSince = -1;
            priorLast = last;

            var absolute = lap >= 1 && progress >= 0 && !pit ? lap + progress : -1;
            var distance = absolute - previousProgress;
            if (absolute < 0 || previousProgress < 0 || distance < -.015 || distance > .12 || time - previousTime > 1)
                crossingIndex = -1;
            else if (distance > 0 && time > previousTime)
            {
                for (int circuit = (int)previousProgress; circuit <= (int)absolute; circuit++)
                {
                    for (var sector = 0; sector < boundaries.Length; sector++)
                    {
                        var marker = circuit + boundaries[sector];
                        if (previousProgress >= marker || absolute < marker) continue;
                        var index = circuit * boundaries.Length + sector;
                        var at = previousTime + (time - previousTime) * (marker - previousProgress) / distance;
                        if (index == crossingIndex + 1 && crossingIndex >= 0)
                        {
                            var copy = (double?[])Sectors.Clone();
                            copy[crossingIndex % boundaries.Length] = at - crossingTime;
                            Sectors = copy;
                        }
                        crossingIndex = index;
                        crossingTime = at;
                    }
                }
            }
            previousProgress = absolute;
            previousTime = time;
        }
    }
}
