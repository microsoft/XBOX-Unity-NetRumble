#nullable enable

using System;
using NetRumble.Adapters.PlayFab;
using NetRumble.Adapters.PlayFab.Runtime;
using NUnit.Framework;

namespace NetRumble.Tests.EditMode
{
    public sealed class PlayerTextQueueTests
    {
        [Test]
        public void TextsComeOutInOrder()
        {
            var queue = new PlayerTextQueue(capacity: 3, maxLength: 16);
            Add(queue, "PlayerA", "one");
            Add(queue, "PlayerB", "two");

            AssertOldest(queue, "PlayerA", "one");
            queue.RemoveOldest();
            AssertOldest(queue, "PlayerB", "two");
            queue.RemoveOldest();
            Assert.That(queue.Count, Is.EqualTo(0));
        }

        [Test]
        public void FullQueueDropsTheOldest()
        {
            var queue = new PlayerTextQueue(capacity: 2, maxLength: 16);
            Add(queue, "PlayerA", "one");
            Add(queue, "PlayerB", "two");
            Add(queue, "PlayerC", "three");

            Assert.That(queue.Count, Is.EqualTo(2));
            AssertOldest(queue, "PlayerB", "two");
            queue.RemoveOldest();
            AssertOldest(queue, "PlayerC", "three");
        }

        [Test]
        public void ClearEmptiesTheQueue()
        {
            var queue = new PlayerTextQueue(capacity: 2, maxLength: 16);
            Add(queue, "PlayerA", "one");
            Add(queue, "PlayerB", "two");

            queue.Clear();
            Assert.That(queue.Count, Is.EqualTo(0));

            Add(queue, "PlayerC", "three");
            AssertOldest(queue, "PlayerC", "three");
        }

        private static void Add(PlayerTextQueue queue, string sender, string text)
        {
            Assert.That(EntityId.FromText(sender, out var id).Failed, Is.False);
            text.AsSpan().CopyTo(queue.NextSlot());
            queue.Add(id, text.Length);
        }

        private static void AssertOldest(PlayerTextQueue queue, string sender, string text)
        {
            Assert.That(queue.OldestSender.CopyToString(), Is.EqualTo(sender));
            Assert.That(queue.OldestText.ToString(), Is.EqualTo(text));
        }
    }
}
