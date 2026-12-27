using System.Collections.Generic;
using System.Linq;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.Infrastructure;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies unfiltered test-name echo when run-tests finds nothing under a filter.
    /// </summary>
    public sealed class RunTestsUnfilteredFilterEchoTests
    {
        /// <summary>
        /// What: a retrieved list appends the exact filter-mismatch sentence and copies echo fields.
        /// </summary>
        [Test]
        public void ApplyIfRetrieved_WhenFilterMisses_AppendsExactMessageAndEchoFields()
        {
            RunTestsResponse response = CreateNoTestsResponse();
            RunTestsUnfilteredTestListResult result = RunTestsListedTestFactory.ListOf("Example.Tests.Alpha", "Example.Tests.Beta");

            RunTestsUnfilteredFilterEcho.ApplyIfRetrieved(
                response,
                TestFilterType.regex,
                "Missing.*",
                result);

            Assert.That(
                response.Message,
                Is.EqualTo(
                    "No tests found matching the specified filter criteria. No tests matched FilterType 'regex' with FilterValue 'Missing.*'. 2 test(s) exist in this TestMode without the filter; compare UnfilteredTestNames against the filter value."));
            Assert.That(response.FilterType, Is.EqualTo("regex"));
            Assert.That(response.FilterValue, Is.EqualTo("Missing.*"));
            Assert.That(response.UnfilteredTestCount, Is.EqualTo(2));
            Assert.That(
                response.UnfilteredTestNames,
                Is.EqualTo(new List<string> { "Example.Tests.Alpha", "Example.Tests.Beta" }));
        }

        /// <summary>
        /// What: 21 retrieved names keep UnfilteredTestCount at 21 and cap UnfilteredTestNames at 20.
        /// </summary>
        [Test]
        public void ApplyIfRetrieved_WhenTwentyOneNames_CapsListedNamesAndKeepsTotalCount()
        {
            List<string> supplied = new List<string>(21);
            for (int index = 1; index <= 21; index++)
            {
                supplied.Add("Example.Tests.Test" + index.ToString("00"));
            }

            RunTestsResponse response = CreateNoTestsResponse();
            RunTestsUnfilteredFilterEcho.ApplyIfRetrieved(
                response,
                TestFilterType.exact,
                "Missing.Test",
                RunTestsListedTestFactory.ListOf(supplied.ToArray()));

            List<string> expectedListed = supplied.GetRange(0, 20);
            Assert.That(response.UnfilteredTestCount, Is.EqualTo(21));
            Assert.That(response.UnfilteredTestNames, Is.EqualTo(expectedListed));
            Assert.That(
                response.Message,
                Is.EqualTo(
                    "No tests found matching the specified filter criteria. No tests matched FilterType 'exact' with FilterValue 'Missing.Test'. 21 test(s) exist in this TestMode without the filter; compare UnfilteredTestNames against the filter value."));
        }

        /// <summary>
        /// What: a category filter that matches nothing is answered with the categories that exist, most tests
        /// first, instead of test names, which do not show their categories.
        /// </summary>
        [Test]
        public void ApplyIfRetrieved_WhenCategoryMisses_NamesTheExistingCategories()
        {
            RunTestsResponse response = CreateNoTestsResponse();

            RunTestsUnfilteredFilterEcho.ApplyIfRetrieved(
                response,
                TestFilterType.category,
                "Smok",
                RunTestsUnfilteredTestListResult.Success(new[]
                {
                    RunTestsListedTestFactory.InCategories("Example.Tests.Alpha", "Fast"),
                    RunTestsListedTestFactory.InCategories("Example.Tests.Beta", "Smoke", "Fast")
                }));

            JObject json = Serialize(response);
            Assert.That(
                (string)json["Message"],
                Is.EqualTo(
                    "No tests found matching the specified filter criteria. No tests matched FilterType 'category' with FilterValue 'Smok'. 2 test(s) exist in this TestMode without the filter; UnfilteredCategories names their categories."));
            Assert.That((string)json["FilterType"], Is.EqualTo("category"));
            Assert.That((int)json["UnfilteredTestCount"], Is.EqualTo(2));
            Assert.That(
                json["UnfilteredCategories"].ToString(Formatting.None),
                Is.EqualTo("[{\"Name\":\"Fast\",\"TestCount\":2},{\"Name\":\"Smoke\",\"TestCount\":1}]"));
            Assert.That(json.Property("UnfilteredTestNames"), Is.Null);
        }

        /// <summary>
        /// What: more categories than the cap are cut off, and the message says how many exist.
        /// </summary>
        [Test]
        public void ApplyIfRetrieved_WhenCategoryMissesAmongMany_CapsTheCategoriesAndSaysSo()
        {
            RunTestsResponse response = CreateNoTestsResponse();
            string[] categories = Enumerable.Range(1, 51).Select(index => "Category" + index).ToArray();

            RunTestsUnfilteredFilterEcho.ApplyIfRetrieved(
                response,
                TestFilterType.category,
                "Missing",
                RunTestsUnfilteredTestListResult.Success(new[]
                {
                    RunTestsListedTestFactory.InCategories("Example.Tests.Alpha", categories)
                }));

            Assert.That(response.UnfilteredCategories.Length, Is.EqualTo(50));
            Assert.That(
                response.Message,
                Does.EndWith("UnfilteredCategories names the 50 largest of their 51 categories."));
        }

        /// <summary>
        /// What: a failed retrieve leaves the original message and omits echo fields from JSON.
        /// </summary>
        [Test]
        public void ApplyIfRetrieved_WhenNotRetrieved_LeavesMessageAndOmitsEchoFieldsFromJson()
        {
            RunTestsResponse response = CreateNoTestsResponse();

            RunTestsUnfilteredFilterEcho.ApplyIfRetrieved(
                response,
                TestFilterType.exact,
                "Missing.Test",
                RunTestsUnfilteredTestListResult.NotRetrieved());

            Assert.That(response.Message, Is.EqualTo(RunTestsResponse.NoTestsFoundMessage));
            Assert.That(response.ShouldSerializeFilterType(), Is.EqualTo(false));
            Assert.That(response.ShouldSerializeFilterValue(), Is.EqualTo(false));
            Assert.That(response.ShouldSerializeUnfilteredTestNames(), Is.EqualTo(false));
            Assert.That(response.ShouldSerializeUnfilteredTestCount(), Is.EqualTo(false));

            string json = JsonConvert.SerializeObject(
                response,
                Formatting.None,
                JsonRpcResponseSerializer.Settings);
            JObject parsed = JObject.Parse(json);
            Assert.That(parsed.Property("FilterType"), Is.EqualTo(null));
            Assert.That(parsed.Property("FilterValue"), Is.EqualTo(null));
            Assert.That(parsed.Property("UnfilteredTestNames"), Is.EqualTo(null));
            Assert.That(parsed.Property("UnfilteredTestCount"), Is.EqualTo(null));
        }

        /// <summary>
        /// What: filter-all NoTestsFound omits echo fields even when an unfiltered list is supplied.
        /// </summary>
        [Test]
        public void ApplyIfRetrieved_WhenFilterTypeIsAll_OmitsEchoFieldsFromJson()
        {
            RunTestsResponse response = CreateNoTestsResponse();

            RunTestsUnfilteredFilterEcho.ApplyIfRetrieved(
                response,
                TestFilterType.all,
                "",
                RunTestsListedTestFactory.ListOf("Example.Tests.Alpha"));

            Assert.That(response.Message, Is.EqualTo(RunTestsResponse.NoTestsFoundMessage));
            Assert.That(response.ShouldSerializeFilterType(), Is.EqualTo(false));
            Assert.That(response.ShouldSerializeFilterValue(), Is.EqualTo(false));
            Assert.That(response.ShouldSerializeUnfilteredTestNames(), Is.EqualTo(false));
            Assert.That(response.ShouldSerializeUnfilteredTestCount(), Is.EqualTo(false));

            string json = JsonConvert.SerializeObject(
                response,
                Formatting.None,
                JsonRpcResponseSerializer.Settings);
            JObject parsed = JObject.Parse(json);
            Assert.That(parsed.Property("FilterType"), Is.EqualTo(null));
            Assert.That(parsed.Property("FilterValue"), Is.EqualTo(null));
            Assert.That(parsed.Property("UnfilteredTestNames"), Is.EqualTo(null));
            Assert.That(parsed.Property("UnfilteredTestCount"), Is.EqualTo(null));
        }

        private static JObject Serialize(RunTestsResponse response)
        {
            return JObject.Parse(
                JsonConvert.SerializeObject(response, Formatting.None, JsonRpcResponseSerializer.Settings));
        }

        private static RunTestsResponse CreateNoTestsResponse()
        {
            return new RunTestsResponse(
                success: false,
                message: RunTestsResponse.NoTestsFoundMessage,
                completedAt: "2026-01-01T00:00:00.0000000Z",
                testCount: 0,
                passedCount: 0,
                failedCount: 0,
                skippedCount: 0,
                inconclusiveCount: 0,
                xmlPath: null,
                status: RunTestsExecutionStatus.NoTestsFound,
                hasFailures: false,
                noTestsFound: true,
                noTestsFoundExplanation: RunTestsResponse.NoTestsFoundExplanationText);
        }
    }
}
