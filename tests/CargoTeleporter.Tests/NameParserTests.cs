using Xunit;

namespace CargoTeleporter.Tests
{
    public class NameParserTests
    {
        [Theory]
        // examples from the README
        [InlineData("Cargo Teleporter [T:Small Cargo Container 2]", true, true, "Small Cargo Container 2", "")]
        [InlineData("Cargo Teleporter [F:Small Cargo Container 2]", true, false, "Small Cargo Container 2", "")]
        [InlineData("Cargo Teleporter [G:Static 7763] [T:Small Cargo Container 2]", true, true, "Small Cargo Container 2", "Static 7763")]
        [InlineData("x [t:Box]", true, true, "Box", "")]                  // mode letter is case insensitive
        [InlineData("x [ T : Box ]", true, true, "Box", "")]              // spaces are ignored
        [InlineData("x [ g : Grid ][f:Box]", true, false, "Box", "Grid")]
        // no tags / broken tags
        [InlineData("plain name", false, false, "", "")]
        [InlineData("", false, false, "", "")]
        [InlineData("[T:", false, false, "", "")]
        [InlineData("[X:foo] [T:Box]", true, true, "Box", "")]            // unknown mode letter is skipped
        [InlineData("[[T:Box]", true, true, "Box", "")]
        [InlineData("[nocolon] [T:Box]", true, true, "Box", "")]
        [InlineData("[T:]", true, true, "", "")]                           // direction without a block
        // a later tag wins until both a block and a grid are set (the original behaviour)
        [InlineData("[T:A][T:B][G:Z]", true, true, "B", "Z")]
        public void Parse_reads_the_tags(string name, bool hasMode, bool sending, string block, string grid)
        {
            var target = NameParser.Parse(name);

            Assert.Equal(hasMode, target.HasMode);
            Assert.Equal(sending, target.Sending);
            Assert.Equal(block, target.Block);
            Assert.Equal(grid, target.Grid);
        }

        [Fact]
        public void An_empty_grid_tag_still_counts_as_a_grid_tag()
        {
            Assert.True(NameParser.Parse("x [G:]").HasGrid);
        }

        [Fact]
        public void HasAny_is_false_without_tags_and_true_with_a_grid_tag()
        {
            Assert.False(NameParser.Parse("x").HasAny);
            Assert.True(NameParser.Parse("x [G:A]").HasAny);
        }

        [Theory]
        [InlineData("Cargo Teleporter [T:Box]", "Cargo Teleporter")]
        [InlineData("Tele [G:Grid 2] [F:New] Extra", "Tele Extra")]
        [InlineData("[T:Old]", "")]
        [InlineData("A [T:x]  B [F:y]", "A B")]                           // leftover spacing is tidied
        [InlineData(null, "")]
        [InlineData("keep [not a tag] me", "keep [not a tag] me")]       // brackets that are not tags stay
        public void Strip_removes_the_tags(string name, string expected)
        {
            Assert.Equal(expected, NameParser.Strip(name));
        }
    }
}
