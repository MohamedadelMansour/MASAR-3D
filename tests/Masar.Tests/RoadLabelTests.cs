using Masar.Core;
namespace Masar.Tests;
public class RoadLabelTests
{
    [Theory] [InlineData(200, 100)] [InlineData(5000, 100)] [InlineData(10000, 200)] [InlineData(25000, 500)]
    public void Stations_stay_apart_on_paper(double scale, double step) => Assert.Equal(step, Export.StationStep(scale));
}
