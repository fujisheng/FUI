using System;
using FUI.Navigation;
using FUI.Resources;
using FUI.Transitions;
using NUnit.Framework;
using Unity.PerformanceTesting;

namespace FUI.Tests
{
    public sealed class NavigatorPerformanceTests
    {
        const int SampleCount = 30;

        [Test]
        public void CachedRouteReuseThirtyTimesDoesNotCreateViews()
        {
            var provider = new TestViewProvider();
            var manager = new Navigator(provider, new TestExecutionContext());
            manager.Initialize();
            var route = new RouteHarness().Create(
                "CachedGate",
                new RoutePolicy(cacheMode: CacheMode.KeepAlive));
            var initial = manager.Open(route);
            manager.Close(initial);

            for (var index = 0; index < SampleCount; index++)
            {
                var handle = manager.Open(route);
                manager.Close(handle);
            }

            Assert.That(provider.CreateCount, Is.EqualTo(1));
            manager.Shutdown();
        }

        [Test, Performance]
        [Category("Performance")]
        public void ColdOpenMeasuresConstructBindingAndCommitThirtyTimes()
        {
            var provider = new TestViewProvider();
            var manager = new Navigator(provider, new TestExecutionContext());
            manager.Initialize();
            var route = new RouteHarness().Create("ColdPerformance");

            Measure.Method(() =>
                {
                    var handle = manager.Open(route);
                    manager.Close(handle);
                })
                .WarmupCount(5)
                .MeasurementCount(SampleCount)
                .IterationsPerMeasurement(1)
                .GC()
                .Run();

            Assert.That(provider.CreateCount, Is.EqualTo(35));
            manager.Shutdown();
        }

        [Test, Performance]
        [Category("Performance")]
        public void CachedRouteReuseMeasuresThirtyTimesWithoutCreatingAnotherView()
        {
            var provider = new TestViewProvider();
            var manager = new Navigator(provider, new TestExecutionContext());
            manager.Initialize();
            var route = new RouteHarness().Create(
                "CachedPerformance",
                new RoutePolicy(cacheMode: CacheMode.KeepAlive));
            var initial = manager.Open(route);
            manager.Close(initial);

            Measure.Method(() =>
                {
                    var handle = manager.Open(route);
                    manager.Close(handle);
                })
                .WarmupCount(5)
                .MeasurementCount(SampleCount)
                .IterationsPerMeasurement(1)
                .GC()
                .Run();

            Assert.That(provider.CreateCount, Is.EqualTo(1));
            manager.Shutdown();
        }

        [Test]
        public void TickWithKeepAliveAndNonExpiredTimedCacheAllocatesZeroBytesAfterWarmup()
        {
            var provider = new TestViewProvider();
            var manager = new Navigator(provider, new TestExecutionContext());
            manager.Initialize();
            var keepAlive = new RouteHarness().Create("TickKeepAlive", new RoutePolicy(cacheMode: CacheMode.KeepAlive));
            var timed = new RouteHarness().Create("TickTimed", new RoutePolicy(cacheMode: CacheMode.Timed, cacheDuration: 100f));

            manager.Close(manager.Open(keepAlive));
            manager.Close(manager.Open(timed));
            manager.Tick(0.016f);

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 64; i++)
            {
                manager.Tick(0.001f);
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(allocated, Is.Zero);
            manager.Shutdown();
        }
    }
}
