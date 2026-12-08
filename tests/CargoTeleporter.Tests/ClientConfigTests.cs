using Xunit;

namespace CargoTeleporter.Tests
{
    public class ClientConfigTests
    {
        [Theory]
        [InlineData("#00FF00", 0, 255, 0)]
        [InlineData("ffaa00", 255, 170, 0)]       // no '#', any case
        [InlineData(" 10, 20 ,30", 10, 20, 30)]   // R,G,B with spaces
        public void GlowColor_parses_the_supported_formats(string text, int r, int g, int b)
        {
            Assert.True(GlowColor.TryParse(text, out var color));
            Assert.Equal(r, color.R);
            Assert.Equal(g, color.G);
            Assert.Equal(b, color.B);
        }

        [Theory]
        [InlineData("0,256,0")]   // channel too big
        [InlineData("0,-1,0")]    // negative channel
        [InlineData("1,2")]       // wrong number of channels
        [InlineData("#0F0")]      // short hex is not supported
        [InlineData("green")]
        [InlineData("")]
        [InlineData(null)]
        public void GlowColor_rejects_anything_else(string text)
        {
            Assert.False(GlowColor.TryParse(text, out _));
        }

        [Fact]
        public void GlowColor_prints_as_hex()
        {
            Assert.Equal("#00FF10", new GlowColor(0, 255, 16).ToString());
        }

        [Fact]
        public void Defaults_are_green_working_and_amber_idle_with_the_custom_glow_on()
        {
            var config = ClientConfig.Default;

            Assert.True(config.CustomGlow);
            Assert.Equal("#00FF00", config.WorkingGlow.ToString());
            Assert.Equal("#FFAA00", config.IdleGlow.ToString());
        }

        [Fact]
        public void Parse_reads_all_settings_in_both_color_formats()
        {
            var config = ClientConfig.Parse("; hi\n[CargoTeleporter]\nCustomGlow=false\nWorkingGlowColor=#0000FF\nIdleGlowColor = 255, 0, 255\n");

            Assert.False(config.CustomGlow);
            Assert.Equal("#0000FF", config.WorkingGlow.ToString());
            Assert.Equal("#FF00FF", config.IdleGlow.ToString());
        }

        [Fact]
        public void Invalid_values_keep_their_default()
        {
            var config = ClientConfig.Parse("[CargoTeleporter]\nWorkingGlowColor=banana\nCustomGlow=maybe\nIdleGlowColor=\n");

            Assert.True(config.CustomGlow);
            Assert.Equal("#00FF00", config.WorkingGlow.ToString());
            Assert.Equal("#FFAA00", config.IdleGlow.ToString());
        }

        [Fact]
        public void Other_sections_and_comment_lines_are_ignored()
        {
            Assert.Equal("#00FF00", ClientConfig.Parse("[Other]\nWorkingGlowColor=#FFFFFF").WorkingGlow.ToString());
            Assert.Equal("#00FF00", ClientConfig.Parse("[CargoTeleporter]\n# WorkingGlowColor=#FFFFFF\n").WorkingGlow.ToString());
        }

        [Fact]
        public void The_file_text_round_trips()
        {
            var original = new ClientConfig { CustomGlow = false, WorkingGlow = new GlowColor(1, 2, 3), IdleGlow = new GlowColor(4, 5, 6) };

            var back = ClientConfig.Parse(original.ToFileText());

            Assert.False(back.CustomGlow);
            Assert.Equal("#010203", back.WorkingGlow.ToString());
            Assert.Equal("#040506", back.IdleGlow.ToString());
        }

        [Fact]
        public void The_default_file_parses_to_the_defaults()
        {
            var config = ClientConfig.Parse(ClientConfig.Default.ToFileText());

            Assert.True(config.CustomGlow);
            Assert.Equal("#00FF00", config.WorkingGlow.ToString());
        }

        [Fact]
        public void A_current_file_needs_no_upgrade_but_a_file_missing_a_key_does()
        {
            Assert.False(ClientConfig.NeedsUpgrade(ClientConfig.Default.ToFileText()));
            Assert.True(ClientConfig.NeedsUpgrade("[CargoTeleporter]\nCustomGlow=true\n"));
            Assert.True(ClientConfig.NeedsUpgrade(""));
        }
    }
}
