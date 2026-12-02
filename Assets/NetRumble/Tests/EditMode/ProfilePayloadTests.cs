#nullable enable

using System.Text;
using NetRumble.Game.Profile;
using NetRumble.Platform.Networking;
using NUnit.Framework;

namespace NetRumble.Tests.EditMode
{
    public sealed class ProfilePayloadTests
    {
        [Test]
        public void WriteThenReadKeepsEverySetting()
        {
            var settings = new PlayerSettings();
            settings.SetMasterVolume(0.25f);
            settings.SetMusicVolume(0.5f);
            settings.SetEffectsVolume(0.75f);
            settings.SetVoiceChatVolume(0.125f);
            settings.SetShipStyle(1);
            settings.SetShipColour(2);
            settings.SetFullscreen(!settings.Fullscreen);
            settings.SetShowRosterOverlay(!settings.ShowRosterOverlay);
            settings.SetPracticeOpponents(3);
            settings.SetPowerUpFrequency(0.375f);
            settings.SetControlBindings("{\"bindings\":[]}");
            settings.SetCaptionMode(CaptionMode.Off);

            var read = ProfilePayload.Read(ProfilePayload.Write(settings));

            Assert.That(read, Is.Not.Null);
            AssertSameSettings(settings, read!);
        }

        [Test]
        public void InvalidUtf8ReadsAsNull()
        {
            Assert.That(ProfilePayload.Read(new byte[] { 0xFF, 0xFE, 0xFD }), Is.Null);
        }

        [Test]
        public void TextThatIsNotJsonReadsAsNull()
        {
            Assert.That(ProfilePayload.Read(Encoding.UTF8.GetBytes("not json")), Is.Null);
        }

        [TestCase("")]
        [TestCase("\uFEFF")]
        [TestCase(" \r\n")]
        public void EmptyPayloadReadsAsNull(string payload)
        {
            Assert.That(ProfilePayload.Read(Encoding.UTF8.GetBytes(payload)), Is.Null);
        }

        private static void AssertSameSettings(PlayerSettings expected, PlayerSettings actual)
        {
            Assert.That(actual.MasterVolume, Is.EqualTo(expected.MasterVolume));
            Assert.That(actual.MusicVolume, Is.EqualTo(expected.MusicVolume));
            Assert.That(actual.EffectsVolume, Is.EqualTo(expected.EffectsVolume));
            Assert.That(actual.VoiceChatVolume, Is.EqualTo(expected.VoiceChatVolume));
            Assert.That(actual.ShipStyle, Is.EqualTo(expected.ShipStyle));
            Assert.That(actual.ShipColour, Is.EqualTo(expected.ShipColour));
            Assert.That(actual.Fullscreen, Is.EqualTo(expected.Fullscreen));
            Assert.That(actual.ShowRosterOverlay, Is.EqualTo(expected.ShowRosterOverlay));
            Assert.That(actual.PracticeOpponents, Is.EqualTo(expected.PracticeOpponents));
            Assert.That(actual.PowerUpFrequency, Is.EqualTo(expected.PowerUpFrequency));
            Assert.That(actual.ControlBindings, Is.EqualTo(expected.ControlBindings));
            Assert.That(actual.CaptionMode, Is.EqualTo(expected.CaptionMode));
        }
    }
}
