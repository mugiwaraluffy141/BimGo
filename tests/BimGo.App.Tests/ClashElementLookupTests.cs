using BimGo.Clashes;
using BimGo.Game;
using BimGo.Scene;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BimGo.Tests
{
    [TestClass]
    public sealed class ClashElementLookupTests
    {
        [TestMethod]
        public void LegacyCloneOnlyReference_DoesNotResolveToIdentitylessSceneElement()
        {
            SceneData scene = new()
            {
                Elements = new[]
                {
                    new ElementRecord { ElementId = 0, UniqueId = string.Empty },
                    new ElementRecord { ElementId = 7, UniqueId = string.Empty }
                }
            };
            var byKey = new Dictionary<string, int>();
            for (int i = 0; i < scene.Elements.Length; i++)
            {
                ClashElementLookup.Add(byKey, ClashMerge.ElementKey(scene, i), i);
            }

            ClashElementRef legacy = System.Text.Json.JsonSerializer.Deserialize<ClashElementRef>(
                "{\"cloneKey\":7,\"elementId\":0}");
            Assert.IsFalse(ClashElementLookup.TryResolve(byKey, legacy, out int unresolved));
            Assert.AreEqual(-1, unresolved);

            var real = new ClashElementRef { ElementId = 7 };
            Assert.IsTrue(ClashElementLookup.TryResolve(byKey, real, out int resolved));
            Assert.AreEqual(1, resolved);
        }
    }
}
