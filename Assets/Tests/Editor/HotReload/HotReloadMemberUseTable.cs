using System;
using System.Collections.Generic;

using NUnit.Framework;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// The table of what hot reload does with each way of using a member in code that runs as
    /// ordinary code of another assembly, for each way the member can be out of reach there.
    /// </summary>
    /// <remarks>
    /// Why the outcome is written out for each cell instead of derived: several steps judge a use,
    /// and a use that all of them overlook is applied and fails only when it runs. An outcome that
    /// comes from the same rules could not show that.
    /// </remarks>
    internal static class HotReloadMemberUseTable
    {
        /// <summary>The use is applied and does what it says.</summary>
        internal const string Applied = "+";

        /// <summary>The use is refused, because no rewrite of it would work.</summary>
        internal const string Refused = "-";

        /// <summary>Known limit: refused although every accessor it calls is within reach.</summary>
        internal const string RefusedWithoutNeed = "o";

        /// <summary>Known fault: reported as applied, and out of reach when it runs.</summary>
        internal const string FailsWhenItRuns = "r";

        // For each placeholder, the member that stands for each column of the table.
        private static readonly Dictionary<string, string[]> Members = new Dictionary<string, string[]>
        {
            // open, hidden getter, hidden setter, hidden
            ["{P}"] = new[] { "Open", "HiddenGet", "HiddenSet", "Hidden" },
            ["{I}"] = new[] { "0", "0L", "\"0\"", "'0'" },
            ["{Q}"] = new[] { "OpenPart", "HiddenGetPart", "HiddenSetPart", "HiddenPart" },
            ["{tail}"] = new[]
            {
                "HotReloadMemberUseOpenTail", "HotReloadMemberUseHiddenGetTail",
                "HotReloadMemberUseHiddenSetTail", "HotReloadMemberUseHiddenTail",
            },
            ["{J}"] = new[] { "0u", "0ul", "0f", "0d" },

            // open, hidden
            ["{F}"] = new[] { "OpenField", "HiddenField" },
            ["{static}"] = new[] { "OpenStatic", "HiddenStatic" },
            ["{staticP}"] = new[] { "OpenStaticDigits", "HiddenStaticDigits" },
            ["{const}"] = new[] { "OpenConst", "HiddenConst" },
            ["{ref}"] = new[] { "OpenRef", "HiddenRef" },
            ["{call}"] = new[] { "OpenCall", "HiddenCall" },
            ["{getcall}"] = new[] { "OpenGetCall", "HiddenGetCall" },
            ["{M}"] = new[] { "OpenMethod", "HiddenMethod" },
            ["{staticM}"] = new[] { "OpenStaticMethod", "HiddenStaticMethod" },
            ["{optionalM}"] = new[] { "OpenOptional", "HiddenOptional" },
            ["{paramsM}"] = new[] { "OpenParams", "HiddenParams" },
            ["{byRefM}"] = new[] { "OpenByRef", "HiddenByRef" },
            ["{genericM}"] = new[] { "OpenGeneric", "HiddenGeneric" },
            ["{spanM}"] = new[] { "OpenSpan", "HiddenSpan" },
            ["{refM}"] = new[] { "OpenRefMethod", "HiddenRefMethod" },
            ["{conditionalM}"] = new[] { "OpenConditional", "HiddenConditional" },
            ["{made}"] = new[] { "0", "'0'" },
            ["{E}"] = new[] { "OpenEvent", "HiddenEvent" },
            ["{staticE}"] = new[] { "OpenStaticEvent", "HiddenStaticEvent" },
            ["{keptE}"] = new[] { "OpenKeptEvent", "HiddenKeptEvent" },
            ["{detachedE}"] = new[] { "OpenDetachedEvent", "HiddenDetachedEvent" },
            ["{detachedP}"] = new[] { "OpenDetached", "HiddenDetached" },
            ["{detachedM}"] = new[] { "OpenDetachedMethod", "HiddenDetachedMethod" },
            ["{boxE}"] = new[] { "OpenBoxEvent", "HiddenBoxEvent" },
            ["{itemE}"] = new[] { "OpenItemEvent", "HiddenItemEvent" },
            ["{boxF}"] = new[] { "OpenBoxField", "HiddenBoxField" },
            ["{lidF}"] = new[] { "OpenLidField", "HiddenLidField" },
            ["{countedE}"] = new[] { "OpenCounted", "HiddenCounted" },
            ["{countedM}"] = new[] { "OpenCountUp", "HiddenCountUp" },
            ["{countedX}"] = new[] { "OpenCountUpTwice", "HiddenCountUpTwice" },
            ["{text}"] = new[] { "OpenText", "HiddenText" },
            ["{fifteenM}"] = new[] { "OpenFifteen", "HiddenFifteen" },
            ["{sixteenM}"] = new[] { "OpenSixteen", "HiddenSixteen" },
            ["{staticSixteenM}"] = new[] { "OpenStaticSixteen", "HiddenStaticSixteen" },
            ["{voidSixteenM}"] = new[] { "OpenVoidSixteen", "HiddenVoidSixteen" },
            ["{structF}"] = new[] { "OpenNumber", "HiddenNumber" },
            ["{structP}"] = new[] { "OpenDigits", "HiddenDigits" },
            ["{structM}"] = new[] { "OpenDouble", "HiddenDouble" },
            ["{structE}"] = new[] { "OpenStructEvent", "HiddenStructEvent" },

            // open, hidden, open in a hidden class
            ["{X}"] = new[] { "OpenExtension", "HiddenExtension", "ExtensionOfHiddenClass" },
            ["{staticX}"] = new[]
            {
                "HotReloadMemberUseExtensions.OpenExtension",
                "HotReloadMemberUseExtensions.HiddenExtension",
                "HotReloadMemberUseHiddenExtensions.ExtensionOfHiddenClass",
            },
        };

        // The marks stand in the order of Members. The values that a row starts from are those of
        // the member in the column, on the instance running the body (Own) and on "other" (Other).
        private static readonly Use[] Uses =
        {
            // Properties: reading and writing
            new Use("+ + + +", "got = other.{P};", now => now.Got = now.Other),
            new Use("+ + + +", "got = {P};", now => now.Got = now.Own),
            new Use("+ + + +", "got = this.{P};", now => now.Got = now.Own),
            new Use("+ + + +", "other.{P} = 5;", now => now.Other = 5),
            new Use("+ + + +", "{P} = 5;", now => now.Own = 5),
            new Use("+ + + +", "(other.{P}) = 5;", now => now.Other = 5),
            new Use("+ + + +", "other.{P} = {P};", now => now.Other = now.Own),
            new Use("+ + - -", "got = other.{P} = 5;", now => now.Got = now.Other = 5),
            new Use("+ + + +", "System.Action set = () => other.{P} = 5; set();", now => now.Other = 5),
            new Use("+ + - -", "System.Func<int> set = () => other.{P} = 5; got = set();", now => now.Got = now.Other = 5),
            new Use("+ + + +", "void Set() => other.{P} = 5; Set();", now => now.Other = 5),
            new Use("+ + - -", "int Set() => other.{P} = 5; got = Set();", now => now.Got = now.Other = 5),

            // Properties: reading and writing in one
            new Use("+ - + +", "other.{P} += 5;", now => now.Other += 5),
            new Use("+ - + +", "other.{P} -= 5;", now => now.Other -= 5),
            new Use("+ - + +", "other.{P} *= 2 + 3;", now => now.Other *= 5),
            new Use("+ - + +", "other.{P} /= 5;", now => now.Other /= 5),
            new Use("+ - + +", "other.{P} %= 7;", now => now.Other %= 7),
            new Use("+ - + +", "other.{P} &= 8;", now => now.Other &= 8),
            new Use("+ - + +", "other.{P} |= 33;", now => now.Other |= 33),
            new Use("+ - + +", "other.{P} ^= 5;", now => now.Other ^= 5),
            new Use("+ - + +", "other.{P} <<= 5;", now => now.Other <<= 5),
            new Use("+ - + +", "other.{P} >>= 5;", now => now.Other >>= 5),
            new Use("+ - + +", "{P} += 5;", now => now.Own += 5),
            new Use("+ - + +", "this.{P} += 5;", now => now.Own += 5),
            new Use("+ - - -", "(other.Self.{P}) += 5;", now => now.Other += 5),
            new Use("+ - - -", "got = other.{P} += 5;", now => now.Got = now.Other += 5),
            new Use("+ - - -", "other.{P}++;", now => now.Other++),
            new Use("+ - - -", "other.{P}--;", now => now.Other--),
            new Use("+ - - -", "got = ++other.{P};", now => now.Got = ++now.Other),
            new Use("+ - - -", "got = --other.{P};", now => now.Got = --now.Other),
            new Use("+ + - -", "int rest; (other.{P}, rest) = (5, 1);", now => now.Other = 5),
            new Use("+ + - -", "int a, b; (a, (other.{P}, b)) = (1, (5, 2));", now => now.Other = 5),

            // Properties: after a null check, in a pattern, in an initializer, as a name
            new Use("+ - + -", "got = other?.{P} ?? 3;", now => now.Got = now.Other),
            new Use("+ - + -", "HotReloadMemberUseHost none = null; got = none?.{P} ?? 3;", now => now.Got = 3),
            new Use("+ - + -", "got = other?.Self.{P} ?? 3;", now => now.Got = now.Other),
            new Use("+ - + -", "HotReloadMemberUseHost[] all = { other }; got = all?[0].{P} ?? 3;", now => now.Got = now.Other),
            new Use("+ - + -", "got = other is { {P}: var read } ? read : 3;", now => now.Got = now.Other),
            new Use("+ + - -", "made = new HotReloadMemberUseHost { {P} = 5 };", now => now.Made = 5),
            new Use("+ + - -", "made = new HotReloadMemberUseHost { Self = { {P} = 5 } };", now => now.Made = 5),
            new Use("+ + - -", "made = new HotReloadMemberUseHost { Self = { Self = { {P} = 5 } } };", now => now.Made = 5),
            new Use("+ + + +", "got = nameof(other.{P}) == \"{P}\" ? 1 : 0;", now => now.Got = 1),

            // Indexers
            new Use("+ - + -", "got = other[{I}];", now => now.Got = now.Other),
            new Use("+ - + -", "got = this[{I}];", now => now.Got = now.Own),
            new Use("+ + - -", "other[{I}] = 5;", now => now.Other = 5),
            new Use("+ + - -", "(other[{I}]) = 5;", now => now.Other = 5),
            new Use("+ - - -", "other[{I}] += 5;", now => now.Other += 5),
            new Use("+ - - -", "other[{I}]++;", now => now.Other++),
            new Use("+ - - -", "got = --other[{I}];", now => now.Got = --now.Other),
            new Use("+ + - -", "int rest; (other[{I}], rest) = (5, 1);", now => now.Other = 5),
            new Use("+ - + -", "got = other?[{I}] ?? 3;", now => now.Got = now.Other),
            new Use("+ - + -", "HotReloadMemberUseHost none = null; got = none?[{I}] ?? 3;", now => now.Got = 3),
            new Use("+ - + -", "got = other?.Self[{I}] ?? 3;", now => now.Got = now.Other),
            new Use("+ + - -", "made = new HotReloadMemberUseHost { [{I}] = 5 };", now => now.Made = 5),
            new Use("+ + - -", "made = new HotReloadMemberUseHost { Self = { [{I}] = 5 } };", now => now.Made = 5),
            new Use("+ - + -", "{tail} tail = new {tail}(); got = tail[^1];", now => now.Got = 7),
            new Use("+ - + -", "{tail} tail = new {tail}(); got = tail?[^1] ?? 3;", now => now.Got = 7),
            new Use("+ + - -", "{tail} tail = new {tail}(); tail[^1] = 5; got = tail.Last;", now => now.Got = 5),
            new Use("+ + - -", "{tail} tail = new {tail}(); int rest; (tail[^1], rest) = (5, 1); got = tail.Last;", now => now.Got = 5),
            new Use("+ - - -", "{tail} tail = new {tail}(); tail[^1] += 5; got = tail.Last;", now => now.Got = 12),
            new Use("+ - - -", "{tail} tail = new {tail}(); tail[^1]++; got = tail.Last;", now => now.Got = 8),
            new Use("+ - - -", "{tail} tail = new {tail}(); (tail[^1])++; got = tail.Last;", now => now.Got = 8),
            new Use("+ - + -", "made = new HotReloadMemberUseHost { [{J}] = { Number = 5 } };", now => now.Made = 5),

            // Properties that return an object, which the use goes on with
            new Use("+ + + +", "got = other.{Q}.Number;", now => now.Got = now.Other),
            new Use("+ + + +", "other.{Q}.Number = 5;", now => now.Other = 5),
            new Use("+ + + +", "got = other.{Q}?.Number ?? 3;", now => now.Got = now.Other),
            new Use("+ + + +", "other.{Q} = null; got = other.{Q}?.Number ?? 3;", now => { now.Got = 3; now.Other = -1; }),
            new Use("+ - + -", "got = other?.{Q}.Number ?? 3;", now => now.Got = now.Other),
            new Use("+ - + -", "got = other?.Self.{Q}.Number ?? 3;", now => now.Got = now.Other),
            new Use("+ - - -", "other.{Q} ??= new HotReloadMemberUsePart(5);", now => { }),
            new Use("+ - - -", "other.{Q} = null; other.{Q} ??= new HotReloadMemberUsePart(5);", now => now.Other = 5),
            new Use("+ - + -", "got = other is { {Q}: { Number: var read } } ? read : 3;", now => now.Got = now.Other),
            new Use("+ - + -", "made = new HotReloadMemberUseHost { {Q} = { Number = 5 } };", now => now.Made = 5),
            new Use("+ - + -", "made = new HotReloadMemberUseHost { Self = { {Q} = { Number = 5 } } };", now => now.Made = 5),
            new Use("+ + + +", "made = new HotReloadMemberUseHost { {Q} = { } };", now => now.Made += 0),
            new Use("+ + + +", "made = new HotReloadMemberUseHost { {Q} = { Inner = { } } };", now => now.Made += 0),

            // Properties that return a reference
            new Use("+ -", "got = other.{ref};", now => now.Got = now.Other),
            new Use("+ -", "other.{ref} = 5;", now => now.Other = 5),
            new Use("+ -", "other.{ref} += 5;", now => now.Other += 5),
            new Use("+ -", "other.{ref}++;", now => now.Other++),
            new Use("+ -", "int rest; (other.{ref}, rest) = (5, 1);", now => now.Other = 5),
            new Use("+ -", "made = new HotReloadMemberUseHost { {ref} = 5 };", now => now.Made = 5),
            new Use("+ -", "made = new HotReloadMemberUseHost { Self = { {ref} = 5 } };", now => now.Made = 5),
            new Use("+ -", "ref int place = ref other.{ref}; place = 5;", now => now.Other = 5, Places.Closure),

            // Fields, and static properties
            new Use("+ +", "got = other.{F};", now => now.Got = now.Other),
            new Use("+ +", "got = {F};", now => now.Got = now.Own),
            new Use("+ +", "other.{F} = 5;", now => now.Other = 5),
            new Use("+ +", "{F} = 5;", now => now.Own = 5),
            new Use("+ +", "other.{F} = {F};", now => now.Other = now.Own),
            new Use("+ +", "got = other.{F} = 5;", now => now.Got = now.Other = 5),
            new Use("+ +", "other.{F} += 5;", now => now.Other += 5),
            new Use("+ +", "other.{F}++;", now => now.Other++),
            new Use("+ +", "got = --other.{F};", now => now.Got = --now.Other),
            new Use("+ +", "int rest; (other.{F}, rest) = (5, 1);", now => now.Other = 5),
            new Use("+ +", "ref int place = ref other.{F}; place = 5;", now => now.Other = 5, Places.Closure),
            new Use("+ +", "System.Threading.Interlocked.Add(ref other.{F}, 5);", now => now.Other += 5),
            new Use("+ -", "got = other?.{F} ?? 3;", now => now.Got = now.Other),
            new Use("+ -", "got = other?.Self.{F} ?? 3;", now => now.Got = now.Other),
            new Use("+ +", "got = other?.OpenMethod({F}) - other.OpenMethod(0) ?? 3;", now => now.Got = now.Own),
            new Use("+ -", "made = new HotReloadMemberUseHost { {F} = 5 };", now => now.Made = 5),
            new Use("+ -", "made = new HotReloadMemberUseHost { Self = { {F} = 5 } };", now => now.Made = 5),
            new Use("+ -", "got = other is { {F}: var read } ? read : 3;", now => now.Got = now.Other),
            new Use("+ -", "other.{F} = await System.Threading.Tasks.Task.FromResult(5);", now => now.Other = 5, Places.Async),
            // A call of a variable with that name, which does evaluate its argument.
            new Use("+ +", "System.Func<int, int> @nameof = value => value; got = @nameof(other.{F});", now => now.Got = now.Other),
            new Use("+ +", "got = {static};", now => now.Got = now.Own),
            new Use("+ +", "got = HotReloadMemberUseHost.{static};", now => now.Got = now.Own),
            new Use("+ +", "got = {staticP};", now => now.Got = now.Own),
            new Use("+ +", "got = HotReloadMemberUseHost.{staticP};", now => now.Got = now.Own),
            new Use("+ +", "{staticP} += 5; got = {staticP}; {staticP} -= 5;", now => now.Got = now.Own + 5),
            new Use("+ +", "got = {const};", now => now.Got = now.Own),
            new Use("+ +", "got = HotReloadMemberUseHost.{const};", now => now.Got = now.Own),

            // Fields and properties that hold a delegate
            new Use("+ +", "got = other.{call}(1);", now => now.Got = now.Other),
            new Use("+ +", "got = {call}(1);", now => now.Got = now.Own),
            new Use("+ +", "got = other.{call}.Invoke(1);", now => now.Got = now.Other),
            new Use("+ +", "got = other.{getcall}(1);", now => now.Got = now.Other),
            new Use("+ +", "got = {getcall}(1);", now => now.Got = now.Own),

            // Methods
            new Use("+ +", "got = other.{M}(1);", now => now.Got = now.Other),
            new Use("+ +", "got = {M}(1);", now => now.Got = now.Own),
            new Use("+ +", "got = other.{M}({M}(1));", now => now.Got = now.Other - 1 + now.Own),
            new Use("+ -", "got = other?.{M}(1) ?? 3;", now => now.Got = now.Other),
            new Use("+ -", "got = other?.Self.{M}(1) ?? 3;", now => now.Got = now.Other),
            new Use("+ -", "HotReloadMemberUseHost[] all = { other }; got = all?[0].{M}(1) ?? 3;", now => now.Got = now.Other),
            new Use("+ -", "System.Func<int, int> call = other.{M}; got = call(1);", now => now.Got = now.Other),
            new Use("+ -", "System.Func<int, int> call = null; call += other.{M}; got = call(1);", now => now.Got = now.Other),
            new Use("+ -", "got = other.{M}(added: 1);", now => now.Got = now.Other),
            new Use("+ +", "got = {staticM}(1);", now => now.Got = now.Own),
            new Use("+ +", "got = HotReloadMemberUseHost.{staticM}(1);", now => now.Got = now.Own),
            new Use("+ -", "System.Func<int, int> call = {staticM}; got = call(1);", now => now.Got = now.Own),
            new Use("+ +", "got = other.{optionalM}(1);", now => now.Got = now.Other),
            new Use("+ -", "got = other.{optionalM}();", now => now.Got = now.Other),
            new Use("+ +", "got = other.{paramsM}(new[] { 1 });", now => now.Got = now.Other),
            new Use("+ -", "got = other.{paramsM}(1);", now => now.Got = now.Other),
            new Use("+ -", "got = other.{paramsM}(1, 2);", now => now.Got = now.Other + 1),
            new Use("+ -", "int one = 1; got = other.{byRefM}(ref one);", now => now.Got = now.Other),
            new Use("+ -", "got = other.{genericM}(1);", now => now.Got = now.Other),
            new Use("+ -", "System.Func<int, int> call = {genericM}<int>; got = call(1);", now => now.Got = now.Own),
            new Use("+ -", "got = other.{spanM}(new[] { 1 });", now => now.Got = now.Other),
            new Use("+ -", "got = other.{refM}();", now => now.Got = now.Other),
            new Use("+ o", "other.{conditionalM}(++got);", now => { }),

            // Extension methods
            new Use("+ + +", "got = other.{X}(1);", now => now.Got = now.Other),
            new Use("+ - -", "got = other?.{X}(1) ?? 3;", now => now.Got = now.Other),
            new Use("+ - -", "System.Func<int, int> call = other.{X}; got = call(1);", now => now.Got = now.Other),
            new Use("+ + +", "got = {staticX}(other, 1);", now => now.Got = now.Other),

            // Constructors
            new Use("+ -", "got = new HotReloadMemberUseHost({made}).MadeWith;", now => now.Got = 1 + now.Column),
            new Use("+ -", "HotReloadMemberUseHost item = new({made}); got = item.MadeWith;", now => now.Got = 1 + now.Column),

            // Events, whose value is the number of handlers
            new Use("+ +", "other.{E} += value => { };", now => now.Other++),
            new Use("+ +", "{E} += value => { };", now => now.Own++),
            new Use("+ +", "(other.{E}) += value => { };", now => now.Other++),
            new Use("+ +", "other.{E} -= HotReloadMemberUseHost.Ignore;", now => now.Other--),
            new Use("+ +", "{E} -= HotReloadMemberUseHost.Ignore;", now => now.Own--),
            new Use("+ +", "System.Action add = () => other.{E} += value => { }; add();", now => now.Other++),
            new Use("+ +", "other.{E} += value => got += value; other.{E}(3);", now => { now.Got = 3; now.Other++; }),
            // The handler's own HiddenField is 1012, that of "other" is 2012.
            new Use("+ +", "other.{E} += value => got = value + HiddenField; other.{E}(3);", now => { now.Got = 1015; now.Other++; }),
            new Use("+ +", "HotReloadMemberUseBox<int> filled = new HotReloadMemberUseBox<int>(); filled.{itemE} += value => { }; got = filled.HandlerCount;", now => now.Got = now.Column == 0 ? 100 : 1000),
            new Use("+ +", "other.{E} += await System.Threading.Tasks.Task.FromResult<System.Action<int>>(value => { });", now => now.Other++, Places.Async),
            new Use("+ +", "{staticE} += HotReloadMemberUseHost.Ignore; got = {staticE}.GetInvocationList().Length; {staticE} -= HotReloadMemberUseHost.Ignore;", now => now.Got = 1),
            new Use("+ +", "HotReloadMemberUseHost.{staticE} += HotReloadMemberUseHost.Ignore; got = {staticE}.GetInvocationList().Length; HotReloadMemberUseHost.{staticE} -= HotReloadMemberUseHost.Ignore;", now => now.Got = 1),
            new Use("+ +", "other.{keptE} += value => { };", now => now.Other++),
            new Use("+ +", "{keptE} -= HotReloadMemberUseHost.Ignore;", now => now.Own--),
            new Use("+ +", "int calls = 0; HotReloadMemberUseHost Next() { calls = calls * 10 + 1; return calls == 1 ? other : this; } System.Action<int> Handler() { calls = calls * 10 + 2; return HotReloadMemberUseHost.Ignore; } Next().{E} += Handler(); got = calls;", now => { now.Got = 12; now.Other++; }),
            new Use("+ +", "other.{E} = null;", now => now.Other = 0),
            new Use("+ +", "got = other.{E}.GetInvocationList().Length;", now => now.Got = now.Other),
            new Use("+ +", "other.{E} = value => got += value; other.{E}(3);", now => { now.Got = 3; now.Other = 1; }),
            new Use("+ +", "other.{E} = value => got += value; other.{E}?.Invoke(3);", now => { now.Got = 3; now.Other = 1; }),
            new Use("+ +", "{E} = value => got = 9; other.{E} = null; other.{E}?.Invoke(3);", now => { now.Own = 1; now.Other = 0; }),
            new Use("- -", "made = new HotReloadMemberUseHost { {E} = null };", now => now.Made = 0),
            new Use("- -", "made = new HotReloadMemberUseHost { Self = { {E} = null } };", now => now.Made = 0),
            new Use("- -", "got = other?.{E}?.GetInvocationList().Length ?? 3;", now => now.Got = now.Other),
            new Use("- -", "got = other?.Self.{E}?.GetInvocationList().Length ?? 3;", now => now.Got = now.Other),
            new Use("- -", "other.{E} ??= value => { };", now => { }),
            new Use("+ +", "got = nameof({E}) == \"{E}\" ? 1 : 0;", now => now.Got = 1),

            // A missing instance, which the detached members do not notice themselves
            new Use("+ +", "HotReloadMemberUseHost none = null; try { none.{detachedE} += HotReloadMemberUseHost.Ignore; } catch (System.NullReferenceException) { got = 1; }", now => now.Got = 1),
            new Use("+ +", "HotReloadMemberUseHost none = null; try { none.{detachedE} -= HotReloadMemberUseHost.Ignore; } catch (System.NullReferenceException) { got = 1; }", now => now.Got = 1),
            new Use("+ +", "HotReloadMemberUseHost none = null; try { got = none.{detachedP}; } catch (System.NullReferenceException) { got = 1; }", now => now.Got = 1),
            new Use("+ +", "HotReloadMemberUseHost none = null; try { none.{detachedP} = 4; } catch (System.NullReferenceException) { got = 1; }", now => now.Got = 1),
            new Use("+ +", "HotReloadMemberUseHost none = null; try { got = none.{detachedM}(); } catch (System.NullReferenceException) { got = 1; }", now => now.Got = 1),
            new Use("+ +", "HotReloadMemberUseHost none = null; try { got = none.{F}; } catch (System.NullReferenceException) { got = 1; }", now => now.Got = 1),
            new Use("+ +", "HotReloadMemberUseHost none = null; try { none.{F} = 4; } catch (System.NullReferenceException) { got = 1; }", now => now.Got = 1),
            new Use("+ +", "HotReloadMemberUseHost none = null; int asked = 0; int Ask() { asked++; return 1; } try { got = none.{M}(Ask()); } catch (System.NullReferenceException) { got = asked; }", now => now.Got = 1),

            // Members used through the type parameter of a generic local function
            new Use("+ -", "void Wire<T>(HotReloadMemberUseBox<T> box) { box.{boxE} += HotReloadMemberUseHost.Ignore; } HotReloadMemberUseBox<int> filled = new HotReloadMemberUseBox<int>(); Wire(filled); got = filled.HandlerCount;", now => now.Got = 1),
            new Use("+ -", "void Fill<T>(HotReloadMemberUseBox<T> box, T value) { box.{boxF} = value; } HotReloadMemberUseBox<int> filled = new HotReloadMemberUseBox<int>(); Fill(filled, 4); got = filled.{boxF};", now => now.Got = 4),
            new Use("+ -", "void Wire<T>(ref T counted) where T : struct, IHotReloadMemberUseCounted { counted.{countedE} += HotReloadMemberUseHost.Ignore; } HotReloadMemberUseCountedValue value = default; Wire(ref value); got = value.Count;", now => now.Got = 1),
            new Use("+ +", "void Wire<T>(T counted) where T : class, IHotReloadMemberUseCounted { counted.{countedE} += HotReloadMemberUseHost.Ignore; } HotReloadMemberUseCountedObject item = new HotReloadMemberUseCountedObject(); Wire(item); got = item.Count;", now => now.Got = 1),
            new Use("+ -", "void Fill<T>(HotReloadMemberUseBox<T[]> box, T value) { box.{boxF} = new[] { value }; } HotReloadMemberUseBox<int[]> filled = new HotReloadMemberUseBox<int[]>(); Fill(filled, 4); got = filled.{boxF}[0];", now => now.Got = 4),
            new Use("+ -", "void Fill<T>(HotReloadMemberUseBox<T>.Lid lid) { lid.{lidF} = 4; } HotReloadMemberUseBox<int>.Lid filled = new HotReloadMemberUseBox<int>.Lid(); Fill(filled); got = filled.{lidF};", now => now.Got = 4),
            new Use("+ -", "void Raise<T>(ref T counted) where T : struct, IHotReloadMemberUseCounted { counted.{countedM}(); } HotReloadMemberUseCountedValue value = default; Raise(ref value); got = value.Count;", now => now.Got = 1),
            new Use("+ -", "void Raise<T>(ref T counted) where T : IHotReloadMemberUseCounted { counted.{countedM}(); } HotReloadMemberUseCountedValue value = default; Raise(ref value); got = value.Count;", now => now.Got = 1),
            new Use("+ -", "ref T First<T>(T[] all) => ref all[0]; void Raise<T>(T[] all) where T : struct, IHotReloadMemberUseCounted { First(all).{countedM}(); } HotReloadMemberUseCountedValue[] values = new HotReloadMemberUseCountedValue[1]; Raise(values); got = values[0].Count;", now => now.Got = 1),
            new Use("+ +", "int Raise<T>() where T : struct, IHotReloadMemberUseCounted { return default(T).{countedM}(); } got = Raise<HotReloadMemberUseCountedValue>();", now => now.Got = 1),
            new Use("+ +", "int Raise<T>() where T : IHotReloadMemberUseCounted, new() { return new T().{countedM}(); } got = Raise<HotReloadMemberUseCountedValue>();", now => now.Got = 1),
            new Use("+ +", "int Raise<T>(System.Func<T> make) where T : struct, IHotReloadMemberUseCounted { return make().{countedM}(); } int asked = 0; got = Raise(() => { asked++; return default(HotReloadMemberUseCountedValue); }); got = got * 10 + asked;", now => now.Got = 11),
            new Use("+ +", "int Raise<T>(T counted) where T : struct, IHotReloadMemberUseCounted { return counted.{countedX}(); } got = Raise(default(HotReloadMemberUseCountedValue));", now => now.Got = 2),

            // Members that no delegate, or only just one, can carry
            new Use("+ -", "got = other.{text}.Length;", now => now.Got = 4),
            new Use("+ +", "got = other.{fifteenM}(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15);", now => now.Got = 16),
            new Use("+ -", "got = other.{sixteenM}(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16);", now => now.Got = 17),
            new Use("+ +", "got = HotReloadMemberUseHost.{staticSixteenM}(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16);", now => now.Got = 17),
            new Use("+ -", "int before = other.OpenField; other.{voidSixteenM}(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16); got = other.OpenField; other.OpenField = before;", now => now.Got = 17),

            // Members of a struct
            new Use("+ -", "HotReloadMemberUseValue value = default; got = value.{structF};", now => { }),
            new Use("+ -", "HotReloadMemberUseValue value = default; value.{structF} = 5; got = 1;", now => now.Got = 1),
            new Use("+ -", "HotReloadMemberUseValue value = default; got = value.{structP};", now => { }),
            new Use("+ -", "HotReloadMemberUseValue value = default; value.{structP} = 5; got = 1;", now => now.Got = 1),
            new Use("+ -", "HotReloadMemberUseValue value = default; got = value.{structM}(4);", now => now.Got = 8),
            new Use("+ -", "HotReloadMemberUseValue value = default; value.{structE} += HotReloadMemberUseHost.Ignore; got = value.HandlerCount;", now => now.Got = 1),
        };

        /// <summary>
        /// The cells of the table that C# allows in code of the kind <paramref name="place"/>.
        /// </summary>
        internal static IEnumerable<Cell> CellsIn(Places place)
        {
            foreach (Use use in Uses)
            {
                if ((use.Places & place) == 0)
                {
                    continue;
                }

                string placeholder = PlaceholderIn(use.Statements);
                string[] marks = use.Marks.Split(' ');
                Assert.That(marks.Length, Is.EqualTo(Members[placeholder].Length), use.Statements);
                for (int column = 0; column < marks.Length; column++)
                {
                    string member = Members[placeholder][column];
                    yield return new Cell(
                        use.Statements.Replace(placeholder, member),
                        marks[column],
                        member.Substring(member.LastIndexOf('.') + 1),
                        column,
                        use.Change);
                }
            }
        }

        private static string PlaceholderIn(string statements)
        {
            foreach (string placeholder in Members.Keys)
            {
                if (statements.Contains(placeholder))
                {
                    return placeholder;
                }
            }

            throw new AssertionException("No placeholder in: " + statements);
        }

        /// <summary>
        /// The kinds of code that run as ordinary code of another assembly.
        /// </summary>
        [Flags]
        internal enum Places
        {
            Closure = 1,
            Async = 2,
            Both = Closure | Async,
        }

        /// <summary>
        /// The values that a use can change: what it leaves in the local variable "got", and the
        /// member of its column on each instance. They start as they are before the use.
        /// </summary>
        internal sealed class Values
        {
            internal Values(int column, int own, int other, int made)
            {
                Column = column;
                Own = own;
                Other = other;
                _made = made;
            }

            private int _made;

            /// <summary>The place of the member in its row, from 0.</summary>
            internal int Column { get; }

            internal int Got { get; set; }

            internal int Own { get; set; }

            internal int Other { get; set; }

            /// <summary>Whether the use leaves an instance in the local variable "made".</summary>
            internal bool IsMade { get; private set; }

            internal int Made
            {
                get
                {
                    return _made;
                }
                set
                {
                    _made = value;
                    IsMade = true;
                }
            }
        }

        /// <summary>
        /// One use of one member.
        /// </summary>
        internal sealed class Cell
        {
            internal Cell(string statements, string mark, string member, int column, Action<Values> change)
            {
                Statements = statements;
                Mark = mark;
                Member = member;
                Column = column;
                Change = change;
            }

            internal string Statements { get; }

            internal string Mark { get; }

            internal string Member { get; }

            internal int Column { get; }

            internal Action<Values> Change { get; }

            // The name of the test case.
            public override string ToString()
            {
                return Mark + " " + Statements;
            }
        }

        /// <summary>
        /// One row of the table: statements that use the member which the placeholder names, and
        /// what they change when they run.
        /// </summary>
        private sealed class Use
        {
            internal Use(string marks, string statements, Action<Values> change, Places places = Places.Both)
            {
                Marks = marks;
                Statements = statements;
                Change = change;
                Places = places;
            }

            internal string Marks { get; }

            internal string Statements { get; }

            internal Action<Values> Change { get; }

            internal Places Places { get; }
        }
    }
}
