using Newtonsoft.Json;
using UnityEditor;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Holds the answer of a finished measurement until a stop takes it.
    /// </summary>
    internal interface IProfileAnswerStore
    {
        void Save(ProfileResponse answer);

        /// <summary>Returns the waiting answer and forgets it; null when none waits.</summary>
        ProfileResponse Take();

        void Clear();
    }

    /// <summary>
    /// Holds the answer in the Editor session, so it survives the domain reload that ended the measurement.
    /// </summary>
    internal sealed class SessionProfileAnswerStore : IProfileAnswerStore
    {
        private const string AnswerKey = "io.github.hatayama.uloopmcp.profile.answer";

        public void Save(ProfileResponse answer)
        {
            SessionState.SetString(AnswerKey, JsonConvert.SerializeObject(answer));
        }

        public ProfileResponse Take()
        {
            string json = SessionState.GetString(AnswerKey, string.Empty);
            Clear();
            return json.Length == 0 ? null : JsonConvert.DeserializeObject<ProfileResponse>(json);
        }

        public void Clear()
        {
            SessionState.EraseString(AnswerKey);
        }
    }
}
