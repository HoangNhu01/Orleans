using Orleans;
using Orleans.Runtime;

namespace Orleans.Grains
{
    public class CounterGrain : Grain, ICounterGrain
    {
        private int _count;

        public Task<int> GetCountAsync()
        {
            return Task.FromResult(_count);
        }

        public Task IncrementAsync()
        {
            _count++;
            return Task.CompletedTask;
        }

        public Task DecrementAsync()
        {
            _count--;
            return Task.CompletedTask;
        }

        public Task ResetAsync()
        {
            _count = 0;
            return Task.CompletedTask;
        }
    }
}
