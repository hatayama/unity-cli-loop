using System.Collections.Generic;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the JSON that stands for a returned value. The rules for structured values are covered through
    /// execute-dynamic-code in CommandRunnerResultValueTests.
    /// </summary>
    public sealed class ValueJsonConverterTests
    {
        /// <summary>
        /// Verifies a single value keeps its JSON type, so that a caller need not parse a text.
        /// </summary>
        [TestCaseSource(nameof(SingleValues))]
        public void Convert_WithASingleValue_KeepsItsJsonType(object value, string expectedJson)
        {
            ConvertedValue converted = ValueJsonConverter.Convert(value);

            Assert.That(converted.Json.ToString(Formatting.None), Is.EqualTo(expectedJson));
            Assert.That(converted.Omitted, Is.Null);
        }

        private static IEnumerable<TestCaseData> SingleValues()
        {
            yield return new TestCaseData(5, "5").SetName("single value: int");
            yield return new TestCaseData(1.5f, "1.5").SetName("single value: float");
            yield return new TestCaseData(true, "true").SetName("single value: bool");
            yield return new TestCaseData("5", "\"5\"").SetName("single value: string");
            yield return new TestCaseData(KeyCode.Space, "\"Space\"").SetName("single value: enum");
            yield return new TestCaseData(null, "null").SetName("single value: null");
        }

        /// <summary>
        /// Verifies a structured value is opened, and what the limits leave out is reported with it.
        /// </summary>
        [Test]
        public void Convert_WithMoreValuesThanTheLimit_ReportsWhatIsLeftOut()
        {
            int[] numbers = new int[ValueJsonConverter.MaxValues + 1];

            ConvertedValue converted = ValueJsonConverter.Convert(numbers);

            Assert.That(((JArray)converted.Json).Count, Is.EqualTo(ValueJsonConverter.MaxValues));
            Assert.That(converted.Omitted, Does.Contain("Left out of Result"));
        }
    }
}
