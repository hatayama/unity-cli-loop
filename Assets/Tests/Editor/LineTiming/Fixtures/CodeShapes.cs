using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.LineTimingFixtures
{
    /// <summary>
    /// One method for each shape of code that is hard to add something to. Each returns a text that depends on every
    /// branch it takes.
    /// </summary>
    internal static class CodeShapes
    {
        internal static string ReturnInsideNestedTry()
        {
            List<string> log = new List<string>();
            string returned = ReturnThroughFinally(log);
            return returned + string.Join(",", log);
        }

        internal static string ThrowAgain()
        {
            try
            {
                CatchAndThrowAgain();
                return "not thrown";
            }
            catch (InvalidOperationException exception)
            {
                return exception.StackTrace.Contains(nameof(ThrowNumber)) ? "trace kept" : exception.StackTrace;
            }
        }

        internal static string UsingAndLock()
        {
            object gate = new object();
            using StringWriter writer = new StringWriter();
            lock (gate)
            {
                using (StringReader reader = new StringReader("a\nb"))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        writer.Write(line + "!");
                    }
                }
            }

            return writer.ToString();
        }

        internal static string Switches()
        {
            StringBuilder log = new StringBuilder();
            foreach (string word in new[] { "one", "two", "three", "four", "five", "six", "seven", "eight" })
            {
                switch (word)
                {
                    case "one":
                        log.Append(1);
                        break;
                    case "two":
                    case "three":
                        log.Append(23);
                        goto case "four";
                    case "four":
                        log.Append(4);
                        break;
                    case "five":
                        log.Append(5);
                        continue;
                    case "six":
                        log.Append(6);
                        break;
                    case "seven":
                        log.Append(7);
                        break;
                    default:
                        log.Append('?');
                        break;
                }

                log.Append(Describe(word.Length)).Append(Describe(word)).Append(' ');
            }

            return log.ToString();
        }

        internal static string LoopsOverCollections()
        {
            Dictionary<string, int> counts = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 };
            int sum = 0;
            foreach (KeyValuePair<string, int> pair in counts)
            {
                sum += pair.Value;
            }

            foreach (int number in new List<int> { 3, 4 })
            {
                if (number == 4)
                {
                    break;
                }

                sum += number;
            }

            do
            {
                sum--;
            }
            while (sum > 4);

            return sum.ToString();
        }

        internal static string ArrayOfTwoDimensions()
        {
            int[,] grid = new int[2, 3];
            for (int row = 0; row < grid.GetLength(0); row++)
            {
                for (int column = 0; column < grid.GetLength(1); column++)
                {
                    grid[row, column] = (row * 10) + column;
                }
            }

            ref int corner = ref grid[1, 2];
            corner += 100;
            return $"{grid[1, 2]} {grid[0, 1]}";
        }

        internal static string SpansAndReferences()
        {
            Span<int> numbers = stackalloc int[4];
            for (int i = 0; i < numbers.Length; i++)
            {
                numbers[i] = i * i;
            }

            ref int last = ref numbers[numbers.Length - 1];
            last += 100;
            Change(ref last, in numbers[1], out int before);
            return $"{numbers[3]} {before}";
        }

        internal static string ClosuresAndLocalFunctions()
        {
            List<Func<int>> functions = new List<Func<int>>();
            for (int i = 0; i < 3; i++)
            {
                int captured = i;
                functions.Add(() => captured++ + i);
            }

            int CountDown(int number)
            {
                return number == 0 ? functions.Count : CountDown(number - 1);
            }

            return string.Join(",", functions.Select(function => function() + function())) + CountDown(3);
        }

        internal static string IteratorWithFinally()
        {
            List<string> log = new List<string>();
            foreach (int number in CountWithFinally(log))
            {
                log.Add(number.ToString());
                if (number == 2)
                {
                    break;
                }
            }

            return string.Join(",", log);
        }

        internal static string AsyncWithException()
        {
            Task<string> task = CatchWhileWaiting();
            return task.IsCompleted ? task.GetAwaiter().GetResult() : "not completed";
        }

        internal static string GenericsAndValues()
        {
            (int small, string text) = Pair(1, "x");
            DateTime day = new DateTime(2020, 2, 28).AddDays(small + 1);
            decimal price = 1.1m * small;
            int? missing = null;
            checked
            {
                small += int.MaxValue - 1;
            }

            return $"{small}{text}{day:MMdd}{price}{missing?.ToString() ?? "none"}{Largest(new[] { 3, 9, 4 })}";
        }

        internal static string JumpOverManyStatements()
        {
            int round = 0;
            long sum = 0;
        again:
            round++;
            if (round % 2 == 0)
            {
                sum += round * 2;
                sum ^= round;
                sum += round * 3;
                sum ^= round;
                sum += round * 5;
                sum ^= round;
                sum += round * 7;
                sum ^= round;
                sum += round * 11;
                sum ^= round;
                sum += round * 13;
                sum ^= round;
                sum += round * 17;
                sum ^= round;
            }

            if (round < 5)
            {
                goto again;
            }

            return sum.ToString();
        }

        private static void ThrowNumber(int number)
        {
            string message = number.ToString();
            throw new InvalidOperationException(message);
        }

        private static string ReturnThroughFinally(List<string> log)
        {
            try
            {
                try
                {
                    log.Add("body");
                    return "returned:";
                }
                finally
                {
                    log.Add("inner");
                }
            }
            finally
            {
                log.Add("outer");
            }
        }

        private static void CatchAndThrowAgain()
        {
            try
            {
                ThrowNumber(7);
            }
            catch (InvalidOperationException)
            {
                GC.KeepAlive("before");
                throw;
            }
        }

        private static string Describe(object value)
        {
            return value switch
            {
                int number when number > 4 => "long",
                int _ => "short",
                string { Length: 3 } text => text.ToUpperInvariant(),
                _ => "-",
            };
        }

        private static void Change(ref int target, in int added, out int before)
        {
            before = target;
            target += added;
            target *= 2;
        }

        private static IEnumerable<int> CountWithFinally(List<string> log)
        {
            try
            {
                for (int i = 1; i < 5; i++)
                {
                    yield return i;
                }
            }
            finally
            {
                log.Add("finally");
            }
        }

        private static async Task<string> CatchWhileWaiting()
        {
            StringBuilder log = new StringBuilder();
            try
            {
                await Task.CompletedTask;
                log.Append("waited;");
                await Task.FromException(new InvalidOperationException("failed;"));
            }
            catch (InvalidOperationException exception)
            {
                log.Append(exception.Message);
            }
            finally
            {
                log.Append("finally");
            }

            return log.ToString();
        }

        private static (TFirst, TSecond) Pair<TFirst, TSecond>(TFirst first, TSecond second)
        {
            return (first, second);
        }

        private static T Largest<T>(IEnumerable<T> values)
            where T : IComparable<T>
        {
            return values.Aggregate((largest, value) => value.CompareTo(largest) > 0 ? value : largest);
        }
    }
}
