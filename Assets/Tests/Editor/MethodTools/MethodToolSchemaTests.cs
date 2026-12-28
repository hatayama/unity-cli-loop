using System.Collections.Generic;
using System.Reflection;
using System.Threading;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Infrastructure;
using DescriptionAttribute = System.ComponentModel.DescriptionAttribute;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the options the CLI offers for a tool written as one method.
    /// </summary>
    public sealed class MethodToolSchemaTests
    {
        /// <summary>
        /// Verifies name, type, default, enum values and description of every option come from the parameters.
        /// </summary>
        [TestCase("name", "{Type:'string',Description:'Whom to greet',DefaultValue:null,Enum:null}")]
        [TestCase("title", "{Type:'string',Description:null,DefaultValue:'Dr.',Enum:null}")]
        [TestCase("count", "{Type:'number',Description:null,DefaultValue:5,Enum:null}")]
        [TestCase("scale", "{Type:'number',Description:null,DefaultValue:1.5,Enum:null}")]
        [TestCase("price", "{Type:'number',Description:null,DefaultValue:2.5,Enum:null}")]
        [TestCase("limit", "{Type:'number',Description:null,DefaultValue:null,Enum:null}")]
        [TestCase("loud", "{Type:'boolean',Description:null,DefaultValue:false,Enum:null}")]
        [TestCase("polite", "{Type:'boolean',Description:null,DefaultValue:true,Enum:null}")]
        [TestCase("pace", "{Type:'string',Description:null,DefaultValue:'Fast',Enum:['Slow','Fast']}")]
        [TestCase("otherPace", "{Type:'string',Description:null,DefaultValue:'Slow',Enum:['Slow','Fast']}")]
        [TestCase("tags", "{Type:'array',Description:null,DefaultValue:null,Enum:null}")]
        [TestCase("paces", "{Type:'array',Description:null,DefaultValue:null,Enum:null}")]
        [TestCase("weights", "{Type:'object',Description:null,DefaultValue:null,Enum:null}")]
        public void Schema_DescribesTheParameter(string parameter, string expectedJson)
        {
            JObject properties = (JObject)ReadSchema(nameof(Greet))["Properties"];

            Assert.That(
                properties[parameter].ToString(Formatting.None),
                Is.EqualTo(JObject.Parse(expectedJson).ToString(Formatting.None)));
        }

        /// <summary>
        /// Verifies the token of the call is not offered as an option.
        /// </summary>
        [Test]
        public void Schema_LeavesOutTheCancellationToken()
        {
            JObject properties = (JObject)ReadSchema(nameof(Greet))["Properties"];

            Assert.That(properties.ContainsKey("ct"), Is.False);
            Assert.That(properties.Count, Is.EqualTo(13));
        }

        /// <summary>
        /// Verifies only a parameter that C# itself would not let a caller leave out is required.
        /// </summary>
        [Test]
        public void Schema_RequiresParametersWithoutADefault()
        {
            Assert.That(ReadSchema(nameof(Greet))["Required"].Values<string>(), Is.EqualTo(new[] { "name" }));
            Assert.That(ReadSchema(nameof(Collect))["Required"], Is.Empty);
        }

        /// <summary>
        /// Verifies a bool without a default is off when it is not given: the CLI has no way to say false.
        /// </summary>
        [Test]
        public void Schema_WithABoolWithoutADefault_OffersAFlagThatIsOff()
        {
            JToken schema = ReadSchema(nameof(Toggle));

            Assert.That(schema["Required"], Is.Empty);
            Assert.That((bool)schema["Properties"]["on"]["DefaultValue"], Is.False);
        }

        private enum Pace
        {
            Slow = 10,
            Fast = 20
        }

        private static void Greet(
            [Description("Whom to greet")] string name,
            string title = "Dr.",
            int count = 5,
            float scale = 1.5f,
            decimal price = 2.5m,
            int? limit = null,
            bool loud = false,
            bool polite = true,
            Pace pace = Pace.Fast,
            Pace? otherPace = Pace.Slow,
            string[] tags = null,
            List<Pace> paces = null,
            Dictionary<string, float> weights = null,
            CancellationToken ct = default)
        {
        }

        private static void Collect(params string[] names)
        {
        }

        private static void Toggle(bool on)
        {
        }

        // As the CLI gets it, written and read again.
        private static JObject ReadSchema(string method)
        {
            MethodInfo info = typeof(MethodToolSchemaTests).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static);
            MethodTool tool = new("schema-test", info);
            return JObject.Parse(JsonConvert.SerializeObject(tool.ParameterSchema));
        }
    }
}
