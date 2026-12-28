using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor.Profiling;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Finds the place in the project behind the call stacks the Profiler records for allocations. A frame can have tens
    /// of thousands of them, so each address is looked up once.
    /// </summary>
    internal sealed class AllocationPlaces
    {
        private readonly string _projectRoot;
        private readonly IProfiledCode _code;
        private readonly Dictionary<ulong, AllocationPlace> _placesByAddress = new Dictionary<ulong, AllocationPlace>();
        private readonly List<ulong> _stack = new List<ulong>();

        internal AllocationPlaces(string projectRoot, IProfiledCode code)
        {
            if (string.IsNullOrEmpty(projectRoot))
            {
                throw new ArgumentException("The project root is needed for project-relative paths.", nameof(projectRoot));
            }

            _projectRoot = projectRoot.Replace('\\', '/').TrimEnd('/') + "/";
            _code = code ?? throw new ArgumentNullException(nameof(code));
        }

        /// <summary>
        /// Returns the address of the innermost project code on the stack of an allocation, or zero when there is none.
        /// </summary>
        internal ulong FindSite(RawFrameDataView frame, int sampleIndex)
        {
            frame.GetSampleCallstack(sampleIndex, _stack);
            foreach (ulong address in _stack)
            {
                if (!_placesByAddress.TryGetValue(address, out AllocationPlace place))
                {
                    place = FindPlace(frame.ResolveMethodInfo(address), address);
                    _placesByAddress.Add(address, place);
                }

                if (place != null)
                {
                    return address;
                }
            }

            return 0;
        }

        /// <summary>
        /// Returns the place of a site that FindSite gave, or null for zero.
        /// </summary>
        internal AllocationPlace PlaceOf(ulong site)
        {
            return site == 0 ? null : _placesByAddress[site];
        }

        private AllocationPlace FindPlace(FrameDataView.MethodInfo method, ulong address)
        {
            MethodBase changedMethod = RebuiltCode.FindOriginal(ManagedCodeLine.FindCodeStart(address));
            if (changedMethod != null)
            {
                return FindPlaceOfChangedMethod(changedMethod);
            }

            // The Profiler does not know the source of generic code, and of other code only the first line of the method,
            // which would name a place that does not allocate.
            (string file, int line)? source = ManagedCodeLine.Find(address);
            string path = ToProjectPath(source?.file ?? method.sourceFileName);
            if (path == null)
            {
                return null;
            }

            string name = method.methodName != null && ScriptMethodName.IsMethodMarker(method.methodName)
                ? ScriptMethodName.FromMarker(method.methodName, _code).Display
                : null;
            return new AllocationPlace(name, source.HasValue ? $"{path}:{source.Value.line}" : path);
        }

        // After a hot reload, or with a pause point in it, a method runs in a copy that knows neither its name nor its lines.
        // The compiled lines would be wrong for it, so the file has to do.
        private AllocationPlace FindPlaceOfChangedMethod(MethodBase method)
        {
            string path = ToProjectPath(ManagedCodeLine.FindSourceFile(method));
            return path == null ? null : new AllocationPlace(ScriptMethodName.FromMethod(method).Display, path);
        }

        // Generated code, for example of a uloop snippet, is under Temp and is no project code either.
        private string ToProjectPath(string sourceFile)
        {
            if (string.IsNullOrEmpty(sourceFile))
            {
                return null;
            }

            string normalized = sourceFile.Replace('\\', '/');
            string relative = normalized.StartsWith(_projectRoot, StringComparison.OrdinalIgnoreCase)
                ? normalized.Substring(_projectRoot.Length)
                : normalized;
            if (relative.StartsWith("./", StringComparison.Ordinal))
            {
                relative = relative.Substring(2);
            }

            return relative.StartsWith("Assets/", StringComparison.Ordinal)
                || relative.StartsWith("Packages/", StringComparison.Ordinal)
                    ? relative
                    : null;
        }
    }
}
