using System;
using System.Collections.Generic;
using FUI.RedDot;
using FUI.RedDot.URUI;
using NUnit.Framework;
using UnityEngine;
using URUI.Documents;
using URUI.Hosting;
using UruiElement = URUI.Elements.Element;
using Object = UnityEngine.Object;

namespace FUI.RedDot.URUI.Tests
{
    public sealed class UruiRedDotElementPlayModeTests
    {
        readonly List<GameObject> objects = new List<GameObject>();
        RedDotCenter center;
        Document document;

        [SetUp]
        public void SetUp()
        {
            RedDotRuntime.Shutdown();
            center = new RedDotCenter();
            RedDotRuntime.Configure(center);

            var cameraObject = new GameObject("Main Camera", typeof(Camera));
            cameraObject.tag = "MainCamera";
            objects.Add(cameraObject);

            var hostObject = new GameObject("URUI RedDot Stage");
            objects.Add(hostObject);
            var surface = hostObject.AddComponent<Surface>();
            surface.Input.UseUnityInput = false;
            document = hostObject.AddComponent<Document>();
            document.Surface = surface;
            document.LoadHtml(
                "<!doctype html><html><head></head><body>" +
                "<div id='dotHost'><div id='dotVisual' style='display:flex;'><span id='dotCount'></span></div></div>" +
                "<div id='countHost'><div id='countVisual' style='display:flex;'><span id='countLabel'></span></div></div>" +
                "<div id='autoHost'><div id='autoVisual' style='display:flex;'><span id='autoCount'></span></div></div>" +
                "</body></html>",
                "ui/reddot-urui-tests.html");
        }

        [TearDown]
        public void TearDown()
        {
            RedDotRuntime.Shutdown();
            center?.Dispose();
            for (var index = objects.Count - 1; index >= 0; index--)
            {
                if (objects[index] != null)
                {
                    Object.DestroyImmediate(objects[index]);
                }
            }
            objects.Clear();
        }

        [Test]
        public void InitialHiddenAndRuntimeConfigurationShowsVisualAndClampsCount()
        {
            RedDotRuntime.Shutdown();
            var key = RedDotKey.Root("Inventory");
            center.RegisterCatalog(new RedDotCatalogDefinition(new[] { new RedDotNodeDefinition(key, "Inventory") }));
            var rule = new MutableRule();
            using var registration = center.RegisterRule(key, rule);

            var host = document.Q("autoHost");
            var visual = document.Q("autoVisual");
            var count = document.Q("autoCount");
            using var adapter = new UruiRedDotElement(host, "auto", visual, count, RedDotVisualMode.Auto, 99);

            Assert.That(IsDisplayed(visual), Is.False);
            Assert.That(IsDisplayed(count), Is.False);

            adapter.Key.Value = key;
            rule.Set(120);
            center.Flush();
            Assert.That(IsDisplayed(visual), Is.False);

            RedDotRuntime.Configure(center);
            Assert.That(IsDisplayed(visual), Is.True);
            Assert.That(visual.Style.Get("display"), Is.EqualTo("flex"));
            Assert.That(IsDisplayed(count), Is.True);
            Assert.That(count.Text, Is.EqualTo("99+"));
        }

        [Test]
        public void VisualModesRespectDotCountAndAuto()
        {
            var key = RedDotKey.Root("Mail");
            center.RegisterCatalog(new RedDotCatalogDefinition(new[] { new RedDotNodeDefinition(key, "Mail") }));
            var rule = new MutableRule();
            using var registration = center.RegisterRule(key, rule);

            var dotVisual = document.Q("dotVisual");
            var dotCount = document.Q("dotCount");
            var countVisual = document.Q("countVisual");
            var countLabel = document.Q("countLabel");
            var autoVisual = document.Q("autoVisual");
            var autoCount = document.Q("autoCount");

            using var dotAdapter = new UruiRedDotElement(document.Q("dotHost"), "dot", dotVisual, dotCount, RedDotVisualMode.Dot);
            using var countAdapter = new UruiRedDotElement(document.Q("countHost"), "count", countVisual, countLabel, RedDotVisualMode.Count);
            using var autoAdapter = new UruiRedDotElement(document.Q("autoHost"), "auto", autoVisual, autoCount, RedDotVisualMode.Auto);

            dotAdapter.Key.Value = key;
            countAdapter.Key.Value = key;
            autoAdapter.Key.Value = key;

            rule.Set(1);
            center.Flush();
            Assert.That(IsDisplayed(dotVisual), Is.True);
            Assert.That(IsDisplayed(dotCount), Is.False);
            Assert.That(IsDisplayed(countVisual), Is.True);
            Assert.That(IsDisplayed(countLabel), Is.True);
            Assert.That(countLabel.Text, Is.EqualTo("1"));
            Assert.That(IsDisplayed(autoVisual), Is.True);
            Assert.That(IsDisplayed(autoCount), Is.False);

            rule.Set(2);
            center.Flush();
            Assert.That(IsDisplayed(dotCount), Is.False);
            Assert.That(countLabel.Text, Is.EqualTo("2"));
            Assert.That(IsDisplayed(autoCount), Is.True);
            Assert.That(autoCount.Text, Is.EqualTo("2"));

            rule.Set(0);
            center.Flush();
            Assert.That(IsDisplayed(dotVisual), Is.False);
            Assert.That(IsDisplayed(countVisual), Is.False);
            Assert.That(IsDisplayed(autoVisual), Is.False);
        }

        [Test]
        public void ExplicitReaderIsolatesFromRuntimeAndClearReaderReverts()
        {
            var key = RedDotKey.Root("Fleet");
            center.RegisterCatalog(new RedDotCatalogDefinition(new[] { new RedDotNodeDefinition(key, "Fleet") }));
            var defaultRule = new MutableRule();
            using var defaultReg = center.RegisterRule(key, defaultRule);
            defaultRule.Set(5);
            center.Flush();

            using var firstExplicit = CreateSingleRuleCenter(key, 3);
            using var secondExplicit = CreateSingleRuleCenter(key, 7);

            var visual = document.Q("autoVisual");
            var count = document.Q("autoCount");
            using var adapter = new UruiRedDotElement(document.Q("autoHost"), "fleet", visual, count, RedDotVisualMode.Count, explicitReader: firstExplicit);
            adapter.Key.Value = key;

            Assert.That(IsDisplayed(visual), Is.True);
            Assert.That(count.Text, Is.EqualTo("3"));
            Assert.That(SubscriberCount(center, key), Is.Zero);
            Assert.That(SubscriberCount(firstExplicit, key), Is.EqualTo(1));

            adapter.SetReader(secondExplicit);
            Assert.That(SubscriberCount(firstExplicit, key), Is.Zero);
            Assert.That(SubscriberCount(secondExplicit, key), Is.EqualTo(1));
            Assert.That(count.Text, Is.EqualTo("7"));

            adapter.ClearReader();
            Assert.That(SubscriberCount(secondExplicit, key), Is.Zero);
            Assert.That(SubscriberCount(center, key), Is.EqualTo(1));
            Assert.That(count.Text, Is.EqualTo("5"));
        }

        [Test]
        public void KeySwitchShutdownAndDisposeReleaseSubscriptions()
        {
            var first = RedDotKey.Root("First");
            var second = RedDotKey.Root("Second");
            center.RegisterCatalog(new RedDotCatalogDefinition(new[]
            {
                new RedDotNodeDefinition(first, "First"),
                new RedDotNodeDefinition(second, "Second"),
            }));
            var firstRule = new MutableRule();
            var secondRule = new MutableRule();
            using var firstReg = center.RegisterRule(first, firstRule);
            using var secondReg = center.RegisterRule(second, secondRule);
            firstRule.Set(4);
            center.Flush();

            var visual = document.Q("autoVisual");
            var count = document.Q("autoCount");
            var adapter = new UruiRedDotElement(document.Q("autoHost"), "switch", visual, count, RedDotVisualMode.Count);
            adapter.Key.Value = first;
            Assert.That(IsDisplayed(visual), Is.True);
            Assert.That(count.Text, Is.EqualTo("4"));

            adapter.Key.Value = second;
            Assert.That(IsDisplayed(visual), Is.False);
            Assert.That(SubscriberCount(center, first), Is.Zero);
            Assert.That(SubscriberCount(center, second), Is.EqualTo(1));

            secondRule.Set(2);
            center.Flush();
            Assert.That(IsDisplayed(visual), Is.True);
            Assert.That(count.Text, Is.EqualTo("2"));

            RedDotRuntime.Shutdown();
            Assert.That(IsDisplayed(visual), Is.False);
            Assert.That(SubscriberCount(center, second), Is.Zero);

            RedDotRuntime.Configure(center);
            Assert.That(IsDisplayed(visual), Is.True);
            Assert.That(SubscriberCount(center, second), Is.EqualTo(1));

            adapter.Dispose();
            Assert.That(SubscriberCount(center, second), Is.Zero);
        }

        static bool IsDisplayed(UruiElement element) => element.Style.Get("display") != "none";

        static int SubscriberCount(RedDotCenter source, RedDotKey key)
        {
            var snapshots = source.GetDiagnosticsSnapshot();
            for (var index = 0; index < snapshots.Length; index++)
            {
                if (snapshots[index].Key == key)
                {
                    return snapshots[index].SubscriberCount;
                }
            }
            return 0;
        }

        static RedDotCenter CreateSingleRuleCenter(RedDotKey key, int initialCount)
        {
            var scoped = new RedDotCenter();
            scoped.RegisterCatalog(new RedDotCatalogDefinition(new[] { new RedDotNodeDefinition(key, key.Value) }));
            var rule = new MutableRule();
            scoped.RegisterRule(key, rule);
            rule.Set(initialCount);
            scoped.Flush();
            return scoped;
        }

        sealed class MutableRule : IRedDotRule
        {
            IRedDotInvalidator invalidator;
            int value;
            public void Start(IRedDotInvalidator owner) => invalidator = owner;
            public RedDotValue Evaluate() => new RedDotValue(value);
            public void Stop() => invalidator = null;
            public void Set(int count)
            {
                value = count;
                invalidator?.Invalidate();
            }
        }
    }
}
