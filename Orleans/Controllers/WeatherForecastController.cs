using Microsoft.AspNetCore.Mvc;
using Orleans;
using Orleans.Grains;

namespace Orleans.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class WeatherForecastController : ControllerBase
    {
        private static readonly string[] Summaries =
        [
            "Freezing",
            "Bracing",
            "Chilly",
            "Cool",
            "Mild",
            "Warm",
            "Balmy",
            "Hot",
            "Sweltering",
            "Scorching",
        ];

        private readonly IGrainFactory _grainFactory;

        public WeatherForecastController(IGrainFactory grainFactory)
        {
            _grainFactory = grainFactory;
        }

        [HttpGet(Name = "GetWeatherForecast")]
        public async Task<IEnumerable<WeatherForecast>> Get()
        {
            // Get a reference to the counter grain
            var counterGrain = _grainFactory.GetGrain<ICounterGrain>("api-request-counter");

            // Increment the counter for this request
            await counterGrain.IncrementAsync();

            // Get the current count
            var requestCount = await counterGrain.GetCountAsync();

            // Generate weather forecasts with request count embedded in summary
            return
            [
                .. Enumerable
                    .Range(1, 5)
                    .Select(index => new WeatherForecast
                    {
                        Date = DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
                        TemperatureC = Random.Shared.Next(-20, 55),
                        Summary =
                            $"{Summaries[Random.Shared.Next(Summaries.Length)]} (Request #{requestCount})",
                    }),
            ];
        }
    }
}
