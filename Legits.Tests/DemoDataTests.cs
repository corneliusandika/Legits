using Legits.Data;
using Legits.Services;

namespace Legits.Tests;

public class DemoDataTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Jam_ambil_demo_selalu_siang_atau_sore(bool past)
    {
        var start = new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < 48; i++)
        {
            var raw = start.AddMinutes(30 * i);
            var pickup = DbInitializer.DaytimePickup(raw, past, start);

            Assert.InRange(Wib.ToWib(pickup).TimeOfDay, TimeSpan.FromHours(11), TimeSpan.FromHours(17));
            // Boleh dimajukan hanya kalau tetap di hari yang sama dan masih di depan "sekarang".
            Assert.True(past ? pickup <= raw : pickup >= raw || (pickup > start && Wib.ToWib(pickup).Date == Wib.ToWib(raw).Date));
            Assert.True((pickup - raw).Duration() < TimeSpan.FromHours(28));
        }
    }
}
