using Xunit;

namespace CargoTeleporter.Tests
{
    public class ServerConfigTests
    {
        [Fact]
        public void Defaults_match_the_block_definitions()
        {
            var config = ServerConfig.Default;

            Assert.Equal(1f, config.PowerLargeMW);
            Assert.Equal(0.5f, config.PowerSmallMW);
            Assert.Equal(1, config.StacksPerCycle);
            Assert.Equal(1, config.CycleSteps);
            Assert.Equal(1f, config.EffectiveIdleLargeMW);   // idle follows working until set
            Assert.Equal(0.5f, config.EffectiveIdleSmallMW);
        }

        [Fact]
        public void Missing_or_empty_text_gives_the_defaults()
        {
            Assert.Equal(1, ServerConfig.Parse("").StacksPerCycle);
            Assert.Equal(1, ServerConfig.Parse(null).CycleSteps);
        }

        [Fact]
        public void Parse_reads_all_settings()
        {
            var config = ServerConfig.Parse("; comment\n[CargoTeleporter]\nPowerLargeBlockMW = 2.5\nPowerSmallBlockMW=0\nStacksPerCycle=5\nCycleSeconds=10\n");

            Assert.Equal(2.5f, config.PowerLargeMW);
            Assert.Equal(0f, config.PowerSmallMW);
            Assert.Equal(5, config.StacksPerCycle);
            Assert.Equal(6, config.CycleSteps); // 10 s is 6 steps of 100 ticks
        }

        [Fact]
        public void Parse_accepts_crlf_and_any_key_case()
        {
            Assert.Equal(3, ServerConfig.Parse("[CargoTeleporter]\r\nStacksPerCycle=3\r\n").StacksPerCycle);
            Assert.Equal(4, ServerConfig.Parse("[cargoteleporter]\nSTACKSPERCYCLE=4").StacksPerCycle);
        }

        [Fact]
        public void Parse_ignores_other_sections()
        {
            Assert.Equal(1, ServerConfig.Parse("[Other]\nStacksPerCycle=9\n").StacksPerCycle);
        }

        [Fact]
        public void Invalid_values_keep_their_default()
        {
            Assert.Equal(1, ServerConfig.Parse("[CargoTeleporter]\nStacksPerCycle=lots\nPowerLargeBlockMW=\n").StacksPerCycle);
            Assert.Equal(1f, ServerConfig.Parse("[CargoTeleporter]\nPowerLargeBlockMW=NaN").PowerLargeMW);
        }

        [Fact]
        public void Out_of_range_values_are_clamped()
        {
            Assert.Equal(100, ServerConfig.Parse("[CargoTeleporter]\nStacksPerCycle=5000").StacksPerCycle);
            Assert.Equal(1, ServerConfig.Parse("[CargoTeleporter]\nStacksPerCycle=-3").StacksPerCycle);
            Assert.Equal(0f, ServerConfig.Parse("[CargoTeleporter]\nPowerLargeBlockMW=-5").PowerLargeMW);
        }

        [Theory]
        [InlineData("0.1", 1)]   // never faster than one step
        [InlineData("1.67", 1)]
        [InlineData("3.34", 2)]
        [InlineData("10", 6)]
        public void CycleSeconds_is_rounded_to_whole_steps(string seconds, int steps)
        {
            Assert.Equal(steps, ServerConfig.Parse("[CargoTeleporter]\nCycleSeconds=" + seconds).CycleSteps);
        }

        [Fact]
        public void Numbers_use_a_dot_whatever_the_culture()
        {
            Assert.Equal(1.5f, ServerConfig.Parse("[CargoTeleporter]\nPowerLargeBlockMW=1.5").PowerLargeMW);
        }

        [Fact]
        public void The_text_sent_to_clients_round_trips()
        {
            var custom = new ServerConfig { PowerLargeMW = 3.25f, PowerSmallMW = 0.75f, StacksPerCycle = 7, CycleSeconds = 5f };

            var back = ServerConfig.Parse(custom.ToFileText());

            Assert.Equal(3.25f, back.PowerLargeMW);
            Assert.Equal(0.75f, back.PowerSmallMW);
            Assert.Equal(7, back.StacksPerCycle);
            Assert.Equal(5f, back.CycleSeconds);
        }

        [Fact]
        public void The_default_file_parses_to_the_defaults()
        {
            var config = ServerConfig.Parse(ServerConfig.Default.ToFileText());

            Assert.Equal(1f, config.PowerLargeMW);
            Assert.Equal(0.5f, config.PowerSmallMW);
            Assert.Equal(1, config.StacksPerCycle);
            Assert.Equal(1, config.CycleSteps);
            Assert.Equal(1f, config.EffectiveIdleLargeMW);
            Assert.Equal(0.5f, config.EffectiveIdleSmallMW);
        }

        // ---- idle power ----

        [Fact]
        public void Idle_power_follows_the_working_power_when_not_set()
        {
            var config = ServerConfig.Parse("[CargoTeleporter]\nPowerLargeBlockMW=3\nPowerSmallBlockMW=2\n");

            Assert.Equal(3f, config.EffectiveIdleLargeMW);
            Assert.Equal(2f, config.EffectiveIdleSmallMW);
        }

        [Fact]
        public void Idle_power_can_be_set_separately_including_to_zero()
        {
            var config = ServerConfig.Parse("[CargoTeleporter]\nPowerLargeBlockMW=3\nIdlePowerLargeBlockMW=0.2\nIdlePowerSmallBlockMW=0\n");

            Assert.Equal(0.2f, config.EffectiveIdleLargeMW);
            Assert.Equal(0f, config.EffectiveIdleSmallMW);
            Assert.Equal(3f, config.PowerLargeMW);
        }

        [Fact]
        public void Invalid_or_negative_idle_values_are_handled()
        {
            Assert.Equal(0f, ServerConfig.Parse("[CargoTeleporter]\nIdlePowerLargeBlockMW=-4").EffectiveIdleLargeMW);
            Assert.Equal(2f, ServerConfig.Parse("[CargoTeleporter]\nPowerLargeBlockMW=2\nIdlePowerLargeBlockMW=x").EffectiveIdleLargeMW);
        }

        [Fact]
        public void An_unset_idle_value_is_written_commented_out_and_stays_unset()
        {
            var text = ServerConfig.Default.ToFileText();

            Assert.Contains("; IdlePowerLargeBlockMW=1", text);
            Assert.Contains("; IdlePowerSmallBlockMW=0.5", text);
            Assert.False(ServerConfig.Parse(text).IdlePowerLargeMW.HasValue);
        }

        [Fact]
        public void A_set_idle_value_is_written_active_and_round_trips()
        {
            var text = new ServerConfig { IdlePowerLargeMW = 0.1f }.ToFileText();

            Assert.Contains("\nIdlePowerLargeBlockMW=0.1", text);
            Assert.DoesNotContain("; IdlePowerLargeBlockMW", text);
            Assert.Equal(0.1f, ServerConfig.Parse(text).IdlePowerLargeMW);
        }

        [Fact]
        public void Idle_values_survive_a_round_trip_with_other_settings()
        {
            var original = ServerConfig.Parse("[CargoTeleporter]\nPowerLargeBlockMW=3\nIdlePowerLargeBlockMW=0.2\nIdlePowerSmallBlockMW=0\n");

            var back = ServerConfig.Parse(original.ToFileText());

            Assert.Equal(0.2f, back.EffectiveIdleLargeMW);
            Assert.Equal(0f, back.EffectiveIdleSmallMW);
            Assert.Equal(3f, back.PowerLargeMW);
        }

        // ---- upgrading an old file ----

        [Fact]
        public void A_current_file_needs_no_upgrade()
        {
            Assert.False(ServerConfig.NeedsUpgrade(ServerConfig.Default.ToFileText()));
            Assert.False(ServerConfig.NeedsUpgrade(new ServerConfig { IdlePowerLargeMW = 0.1f }.ToFileText()));
        }

        [Theory]
        [InlineData("")]
        [InlineData("; header\n[CargoTeleporter]\nPowerLargeBlockMW=3\nPowerSmallBlockMW=0.5\nStacksPerCycle=2\nCycleSeconds=5\n")]
        public void A_file_without_all_the_keys_needs_an_upgrade(string text)
        {
            Assert.True(ServerConfig.NeedsUpgrade(text));
        }

        [Fact]
        public void Upgrading_keeps_the_values_and_adds_the_new_keys()
        {
            var oldFile = "; header\n[CargoTeleporter]\nPowerLargeBlockMW=3\nPowerSmallBlockMW=0.5\nStacksPerCycle=2\nCycleSeconds=5\n";

            var upgradedText = ServerConfig.Parse(oldFile).ToFileText();
            var upgraded = ServerConfig.Parse(upgradedText);

            Assert.Equal(3f, upgraded.PowerLargeMW);
            Assert.Equal(2, upgraded.StacksPerCycle);
            Assert.Equal(5f, upgraded.CycleSeconds);
            Assert.Equal(3f, upgraded.EffectiveIdleLargeMW); // still following the working power
            Assert.False(ServerConfig.NeedsUpgrade(upgradedText));
        }
    }
}
