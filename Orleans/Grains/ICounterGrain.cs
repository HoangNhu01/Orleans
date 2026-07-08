using Orleans;

namespace Orleans.Grains
{
    [Alias("Orleans.Grains.ICounterGrain")]
    public interface ICounterGrain : IGrainWithStringKey
    {
        Task<int> GetCountAsync();
        Task IncrementAsync();
        Task DecrementAsync();
        Task ResetAsync();
    }
}
