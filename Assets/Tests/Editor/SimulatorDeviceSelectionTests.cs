using System.Collections.Generic;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies how a device name given on the command line is matched against the Device
    /// Simulator's device list.
    /// </summary>
    public sealed class SimulatorDeviceSelectionTests
    {
        private static readonly string[] IPhoneFamily =
        {
            "Apple iPhone 12",
            "Apple iPhone 12 Pro",
            "Apple iPhone 12 Pro Max",
            "Apple iPhone 12 mini",
            "Apple iPhone SE (2nd generation)",
            "Google Pixel 5",
        };

        // Unity 6 names its own devices with the screen size at the end.
        private static readonly string[] SizedDevices =
        {
            "Foldable Device (960x2658)",
            "Punch Hole Center (1440x3088)",
            "Punch Hole Left (1080x2340)",
            "Punch Hole Right (1080x2280)",
            "Tablet Large (2048x2732)",
            "Tablet Small (1536x2048)",
            "Wide Pill Cutout (1200x2640)",
            "iOS Classic (750x1334)",
            "iOS Notch Device (1170x2532)",
            "iOS Notch Device Large (1284x2778)",
            "iOS Notch Device Small (1080x2338)",
        };

        private static SimulatorDeviceSelectionResult Resolve(string query, IReadOnlyList<string> names)
        {
            return SimulatorDeviceSelection.Resolve(query, names);
        }

        [Test]
        public void Resolve_ExactNameIgnoringCase_WinsOverLongerNames()
        {
            // Verifies a name that matches whole, in any casing, beats names that merely contain it.
            SimulatorDeviceSelectionResult result = Resolve("apple iphone 12", IPhoneFamily);

            Assert.That(result.Kind, Is.EqualTo(SimulatorDeviceMatchKind.Selected));
            Assert.That(result.DeviceName, Is.EqualTo("Apple iPhone 12"));
        }

        [Test]
        public void Resolve_DuplicateExactNames_IsAmbiguous()
        {
            // Verifies two identical names cannot be told apart and are both reported.
            SimulatorDeviceSelectionResult result = Resolve("Foo", new[] { "Foo", "Foo" });

            Assert.That(result.Kind, Is.EqualTo(SimulatorDeviceMatchKind.Ambiguous));
            Assert.That(result.Candidates, Is.EqualTo(new[] { "Foo", "Foo" }));
        }

        [Test]
        public void Resolve_WordBoundarySuffix_PicksTheBaseModel()
        {
            // Verifies "iPhone 12" selects the base model although the Pro, Pro Max, and mini
            // variants also contain those words.
            SimulatorDeviceSelectionResult result = Resolve("iPhone 12", IPhoneFamily);

            Assert.That(result.Kind, Is.EqualTo(SimulatorDeviceMatchKind.Selected));
            Assert.That(result.DeviceName, Is.EqualTo("Apple iPhone 12"));
        }

        [Test]
        public void Resolve_SuffixNeedsAWordBoundary()
        {
            // Verifies "5" end-matches "Google Pixel 5" only: without the word boundary it would
            // also end-match "Google Pixel 15" and be ambiguous.
            SimulatorDeviceSelectionResult result = Resolve("5", new[] { "Google Pixel 15", "Google Pixel 5" });

            Assert.That(result.Kind, Is.EqualTo(SimulatorDeviceMatchKind.Selected));
            Assert.That(result.DeviceName, Is.EqualTo("Google Pixel 5"));
        }

        [Test]
        public void Resolve_SeveralSuffixMatches_ListsThemInOrder()
        {
            // Verifies several end-matches are reported as candidates in list order, and that a name
            // merely containing the words (Fold 2) is not among them.
            SimulatorDeviceSelectionResult result =
                Resolve("Fold", new[] { "Samsung Galaxy Fold", "Samsung Galaxy Fold 2", "Huawei Mate Fold", "Google Pixel 5" });

            Assert.That(result.Kind, Is.EqualTo(SimulatorDeviceMatchKind.Ambiguous));
            Assert.That(result.Candidates, Is.EqualTo(new[] { "Samsung Galaxy Fold", "Huawei Mate Fold" }));
        }

        [Test]
        public void Resolve_UniqueSubstring_IsSelected()
        {
            // Verifies a fragment found inside exactly one name selects that name.
            SimulatorDeviceSelectionResult result = Resolve("SE (2nd", IPhoneFamily);

            Assert.That(result.Kind, Is.EqualTo(SimulatorDeviceMatchKind.Selected));
            Assert.That(result.DeviceName, Is.EqualTo("Apple iPhone SE (2nd generation)"));
        }

        [Test]
        public void Resolve_SeveralSubstringMatches_ListsThemInOrder()
        {
            // Verifies a fragment found inside several names, none of which ends with it, is ambiguous
            // and lists only those names in list order.
            SimulatorDeviceSelectionResult result = Resolve("iPhone", IPhoneFamily);

            Assert.That(result.Kind, Is.EqualTo(SimulatorDeviceMatchKind.Ambiguous));
            Assert.That(result.Candidates, Is.EqualTo(new[]
            {
                "Apple iPhone 12",
                "Apple iPhone 12 Pro",
                "Apple iPhone 12 Pro Max",
                "Apple iPhone 12 mini",
                "Apple iPhone SE (2nd generation)",
            }));
        }

        [TestCase("ios notch device", "iOS Notch Device (1170x2532)")]
        [TestCase("notch device", "iOS Notch Device (1170x2532)")]
        [TestCase("iOS Notch Device (1170x2532)", "iOS Notch Device (1170x2532)")]
        [TestCase("Notch Device (1170x2532)", "iOS Notch Device (1170x2532)")]
        [TestCase("1284x2778", "iOS Notch Device Large (1284x2778)")]
        public void Resolve_NameWithTrailingSize_MatchesWithAndWithoutTheSize(string query, string expected)
        {
            // Verifies a whole name or its last words pick the device in any letter case, whether or not
            // the query includes the size, although longer names contain the same words.
            SimulatorDeviceSelectionResult result = Resolve(query, SizedDevices);

            Assert.That(result.Kind, Is.EqualTo(SimulatorDeviceMatchKind.Selected));
            Assert.That(result.DeviceName, Is.EqualTo(expected));
        }

        [Test]
        public void Resolve_NamesDifferingOnlyInSize_ListsTheirFullNames()
        {
            // Verifies devices that share a name without the size stay ambiguous, and that the
            // candidates keep the size the caller needs to tell them apart.
            SimulatorDeviceSelectionResult result =
                Resolve("Tablet", new[] { "Tablet (1536x2048)", "Tablet (2048x2732)", "Tablet Small (800x1280)" });

            Assert.That(result.Kind, Is.EqualTo(SimulatorDeviceMatchKind.Ambiguous));
            Assert.That(result.Candidates, Is.EqualTo(new[] { "Tablet (1536x2048)", "Tablet (2048x2732)" }));
        }

        [TestCase("Tablet", "Tablet (1536x2048)", "Tablet", "Tablet")]
        [TestCase("Tablet", "Acme Tablet", "Tablet (1536x2048)", "Tablet (1536x2048)")]
        public void Resolve_CloserMatch_WinsOverLooserOne(string query, string first, string second, string expected)
        {
            // Verifies a whole name beats a name that is whole only without its size, which in turn
            // beats a name that merely ends with the query.
            SimulatorDeviceSelectionResult result = Resolve(query, new[] { first, second });

            Assert.That(result.Kind, Is.EqualTo(SimulatorDeviceMatchKind.Selected));
            Assert.That(result.DeviceName, Is.EqualTo(expected));
        }

        [TestCase("iPhone SE", "Apple iPhone SE (750x1334)")]
        [TestCase("iPhone SE (2nd generation)", "Apple iPhone SE (2nd generation) (750x1334)")]
        public void Resolve_OtherParentheses_ArePartOfTheName(string query, string expected)
        {
            // Verifies only a trailing size is optional: "(2nd generation)" still has to be typed.
            string[] names =
            {
                "Apple iPhone SE (2nd generation) (750x1334)",
                "Apple iPhone SE (2nd generation) Plus (828x1792)",
                "Apple iPhone SE (3rd generation)",
                "Apple iPhone SE (750x1334)",
            };

            SimulatorDeviceSelectionResult result = Resolve(query, names);

            Assert.That(result.Kind, Is.EqualTo(SimulatorDeviceMatchKind.Selected));
            Assert.That(result.DeviceName, Is.EqualTo(expected));
        }

        [Test]
        public void Resolve_NoMatch_IsNotFound()
        {
            // Verifies a name no device contains is reported as not found with no candidates.
            SimulatorDeviceSelectionResult result = Resolve("Nokia", IPhoneFamily);

            Assert.That(result.Kind, Is.EqualTo(SimulatorDeviceMatchKind.NotFound));
            Assert.That(result.DeviceName, Is.Null);
            Assert.That(result.Candidates, Is.Empty);
        }

        [Test]
        public void Resolve_TrimsSurroundingWhitespace()
        {
            // Verifies stray spaces around the name do not prevent a match.
            SimulatorDeviceSelectionResult result = Resolve("  iPhone 12 ", IPhoneFamily);

            Assert.That(result.Kind, Is.EqualTo(SimulatorDeviceMatchKind.Selected));
            Assert.That(result.DeviceName, Is.EqualTo("Apple iPhone 12"));
        }

        [Test]
        public void Resolve_EmptyList_IsNotFound()
        {
            // Verifies an Editor with no devices yields not found rather than an exception.
            SimulatorDeviceSelectionResult result = Resolve("iPhone 12", new string[0]);

            Assert.That(result.Kind, Is.EqualTo(SimulatorDeviceMatchKind.NotFound));
        }
    }
}
