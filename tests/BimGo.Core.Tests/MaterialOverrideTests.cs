using System.Collections.Generic;
using BimGo.Scene;
using Microsoft.VisualStudio.TestTools.UnitTesting;

// The class belongs to the Tests namespace
namespace BimGo.Tests
{
    /// <summary>
    /// QOL round: the glass material override (keyword lists).
    /// </summary>
    [TestClass]
    public sealed class MaterialOverrideTests
    {
        [TestMethod]
        public void ParseKeywords_TrimsSplitsAndDeduplicates()
        {
            List<string> keys = MaterialOverrides.ParseKeywords(" water, Pool ;; WATER ,  ");
            CollectionAssert.AreEqual(new[] { "water", "Pool" }, keys);
            Assert.AreEqual("water, Pool", MaterialOverrides.FormatKeywords(keys));
        }

        [TestMethod]
        public void Settings_SanitiseCleansKeywordLists()
        {
            var settings = new LaunchSettings { GlassKeywords = new List<string> { " glazing ", "", "GLAZING" } };
            settings.Sanitise();
            CollectionAssert.AreEqual(new[] { "glazing" }, settings.GlassKeywords);
        }
    }
}
