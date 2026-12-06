using System.Text.Json;

namespace ConsoleClinet.Services;

public class TimeSyncService
{
    public TimeSpan SimulatedClockSkew { get; set; } = TimeSpan.FromMinutes(5);
    
    public TimeSpan CalculatedOffset { get; private set; } = TimeSpan.Zero;
    public TimeSpan LastRtt { get; private set; } = TimeSpan.Zero;
    
    public DateTime RawClientTime => DateTime.UtcNow + SimulatedClockSkew;
    
    public DateTime SyncedClientTime => RawClientTime + CalculatedOffset;


    public async Task SynchronizeAsync(Func<string, object, Task<string>> sendRequestDelegate)
    {
        long t0 = DateTimeOffset.UtcNow.Add(SimulatedClockSkew).ToUnixTimeMilliseconds();
        
        string responseJson = await sendRequestDelegate("GetServerTime", new { });
        
        long t1 = DateTimeOffset.UtcNow.Add(SimulatedClockSkew).ToUnixTimeMilliseconds();
        
        using var doc = JsonDocument.Parse(responseJson);
        long serverTimeMs = doc.RootElement.GetProperty("serverTimeMs").GetInt64();
        long rttMs = t1 - t0;
        LastRtt = TimeSpan.FromMilliseconds(rttMs);
        
        long estimatedServerTimeMs = serverTimeMs + (rttMs / 2);
        
        long offsetMs = estimatedServerTimeMs - t1;
        CalculatedOffset = TimeSpan.FromMilliseconds(offsetMs);
    }
}