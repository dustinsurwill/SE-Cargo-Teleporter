using Xunit;

namespace CargoTeleporter.Tests
{
    public class TeleporterConfigTests
    {
        [Fact]
        public void Empty_custom_data_gives_the_defaults()
        {
            var config = TeleporterConfig.Read("");

            Assert.True(config.Sending);
            Assert.Equal("", config.Grid);
            Assert.Equal("", config.Block);
            Assert.Equal(0L, config.GridId);
            Assert.Equal(0L, config.BlockId);
        }

        [Fact]
        public void Read_parses_the_section()
        {
            var config = TeleporterConfig.Read("[CargoTeleporter]\nMode=Pull\nGrid=Station 1\nBlock=Cargo [Ore] 2\n");

            Assert.False(config.Sending);
            Assert.Equal("Station 1", config.Grid);
            Assert.Equal("Cargo [Ore] 2", config.Block); // brackets in a name are fine in Custom Data
        }

        [Fact]
        public void Read_ignores_other_sections_and_accepts_case_crlf_and_the_from_synonym()
        {
            var config = TeleporterConfig.Read("[Other]\nBlock=nope\n[cargoteleporter]\r\nmode = from\r\nblock = X = Y\r\n");

            Assert.Equal("X = Y", config.Block);
            Assert.False(config.Sending);
        }

        [Fact]
        public void Read_parses_the_ids_and_ignores_bad_ones()
        {
            var config = TeleporterConfig.Read("[CargoTeleporter]\nMode=Send\nGrid=Old Name\nGridId=123\nBlock=Box\nBlockId=456\n");
            var bad = TeleporterConfig.Read("[CargoTeleporter]\nGridId=abc\nBlockId=\n");

            Assert.Equal(123L, config.GridId);
            Assert.Equal(456L, config.BlockId);
            Assert.Equal("Old Name", config.Grid);
            Assert.Equal(0L, bad.GridId);
            Assert.Equal(0L, bad.BlockId);
        }

        [Fact]
        public void Write_creates_the_section()
        {
            var config = new TeleporterConfig { Sending = true, Grid = "G", Block = "B" };

            Assert.Equal("[CargoTeleporter]\nMode=Send\nGrid=G\nBlock=B", config.Write(""));
        }

        [Fact]
        public void Write_keeps_other_content()
        {
            var config = new TeleporterConfig { Sending = true, Grid = "G", Block = "B" };

            Assert.Equal("my notes\n\n[Other]\nk=v\n\n[CargoTeleporter]\nMode=Send\nGrid=G\nBlock=B",
                config.Write("my notes\n\n[Other]\nk=v"));
        }

        [Fact]
        public void Write_replaces_an_existing_section_and_is_idempotent()
        {
            var config = new TeleporterConfig { Sending = true, Grid = "G", Block = "B" };

            var once = config.Write("[CargoTeleporter]\nMode=Pull\nGrid=old\nBlock=old\n[Other]\nk=v");

            Assert.Equal("[Other]\nk=v\n\n[CargoTeleporter]\nMode=Send\nGrid=G\nBlock=B", once);
            Assert.Equal(once, config.Write(once));
        }

        [Fact]
        public void Write_includes_the_ids_only_when_they_are_set()
        {
            var withIds = new TeleporterConfig { Sending = false, Grid = "G", GridId = 9, Block = "B", BlockId = 8 };
            var withoutIds = new TeleporterConfig { Grid = "G", Block = "B" };

            Assert.Equal("notes\n\n[CargoTeleporter]\nMode=Pull\nGrid=G\nGridId=9\nBlock=B\nBlockId=8", withIds.Write("notes"));
            Assert.Equal("[CargoTeleporter]\nMode=Send\nGrid=G\nBlock=B", withoutIds.Write(""));
        }

        [Fact]
        public void Write_then_Read_round_trips()
        {
            var original = new TeleporterConfig { Sending = false, Grid = "G", GridId = 9, Block = "B", BlockId = 8 };

            var text = original.Write("x");
            var back = TeleporterConfig.Read(text);

            Assert.Equal("G", back.Grid);
            Assert.Equal("B", back.Block);
            Assert.False(back.Sending);
            Assert.Equal(9L, back.GridId);
            Assert.Equal(8L, back.BlockId);
            Assert.Equal(text, back.Write(text));
        }

        [Fact]
        public void A_pull_direction_without_a_target_is_remembered()
        {
            var back = TeleporterConfig.Read(new TeleporterConfig { Sending = false }.Write(""));

            Assert.False(back.Sending);
            Assert.Equal("", back.Grid);
        }

        [Fact]
        public void Merge_applies_typed_tags_and_leaves_absent_ones_alone()
        {
            var config = new TeleporterConfig { Sending = true, Grid = "Stored", Block = "StoredBlock" };

            config.Merge(NameParser.Parse("Tele [F:NewBlock]"));
            Assert.Equal("NewBlock", config.Block);
            Assert.False(config.Sending);
            Assert.Equal("Stored", config.Grid);

            config.Merge(NameParser.Parse("Tele [G:]"));
            Assert.Equal("", config.Grid);

            config.Merge(NameParser.Parse("plain"));
            Assert.Equal("NewBlock", config.Block);
        }

        [Fact]
        public void Merge_clears_the_ids_of_what_was_typed_by_name()
        {
            var config = new TeleporterConfig { Grid = "G", GridId = 9, Block = "B", BlockId = 8 };

            config.Merge(NameParser.Parse("x [T:Other]"));
            Assert.Equal(0L, config.BlockId);
            Assert.Equal(9L, config.GridId);

            config.Merge(NameParser.Parse("x [G:NewGrid]"));
            Assert.Equal(0L, config.GridId);
            Assert.Equal("NewGrid", config.Grid);
        }
    }
}
