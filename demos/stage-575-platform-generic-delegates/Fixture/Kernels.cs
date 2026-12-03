using System;
using System.Collections.Generic;

namespace PlatformGenericDelegates
{
    // Shapes from the WinForms census (#329 swarm G4, "delegate target (ldftn)" and
    // EventHandler`1/Predicate`1 Invoke): CoreLib's Task and CounterGroup, DiagnosticSource's
    // metrics listeners and WinForms' ButtonBase build these platform delegates over lambdas and
    // instance methods, then invoke them.
    public sealed class CommandArgs : EventArgs
    {
        public CommandArgs(int command) { Command = command; }
        public int Command { get; }
    }

    internal sealed class Instrument
    {
        public Instrument(string name, int scale) { Name = name; Scale = scale; }
        public string Name { get; }
        public int Scale { get; }
    }

    // CounterGroup: an instance method bound to EventHandler<EventCommandEventArgs>, stored in a
    // field-like event and raised through it.
    internal sealed class CounterSource
    {
        public event EventHandler<CommandArgs> Command;
        public void Raise(int command) => Command?.Invoke(this, new CommandArgs(command));
    }

    internal sealed class CounterGroup
    {
        private readonly int _weight;
        public int Seen;
        public CounterGroup(CounterSource source, int weight)
        {
            _weight = weight;
            source.Command += new EventHandler<CommandArgs>(OnCommand);
        }
        private void OnCommand(object sender, CommandArgs e) => Seen = Seen * 10 + e.Command * _weight;
        public void Detach(CounterSource source) => source.Command -= OnCommand;
    }

    // ButtonBase.OnFrameChanged: an instance method over Action<object, EventArgs>.
    internal sealed class FrameButton
    {
        public int Frames;
        private void OnFrameChanged(object o, EventArgs e) => Frames += o == this && e == EventArgs.Empty ? 1 : 100;
        public Action<object, EventArgs> Callback() => new Action<object, EventArgs>(OnFrameChanged);
    }

    public static class Kernels
    {
        // String.CompareOrdinal reads String._firstChar, a separate located blocker (lane B, #502).
        private static int Ordinal(string a, string b)
        {
            for (int i = 0; i < a.Length && i < b.Length; i++)
                if (a[i] != b[i]) return a[i] - b[i];
            return a.Length - b.Length;
        }

        // Task.FinishSlow / AddTaskContinuationComplex: a cached static lambda over Predicate<T>.
        public static int PredicateLambdas()
        {
            Predicate<object> isString = o => o is string;
            Predicate<string> isLong = s => s.Length > 3;
            int result = 0;
            if (isString("text")) result += 1;
            if (!isString(7)) result += 10;
            if (isLong("four")) result += 100;
            if (!isLong("abc")) result += 1000;
            return result;
        }

        // AggregationManager.Include: a closure over a captured local and a reference argument.
        public static int PredicateClosures()
        {
            char first = 'S';
            int minimum = 2;
            Predicate<Instrument> include = i => i.Name.Length > 0 && i.Name[0] == first && i.Scale >= minimum;
            var instruments = new[] { new Instrument("System.Runtime", 3), new Instrument("App", 5),
                new Instrument("System.Net", 1), new Instrument("System.Gc", 2) };
            int mask = 0;
            for (int i = 0; i < instruments.Length; i++)
                if (include(instruments[i])) mask |= 1 << i;
            return mask;
        }

        // Predicate<in T> is contravariant: a Predicate<object> viewed as Predicate<string>.
        public static int PredicateContravariance()
        {
            Predicate<object> notNull = o => o != null;
            Predicate<string> view = notNull;
            return (view("x") ? 1 : 0) + (view(null) ? 10 : 0) + (ReferenceEquals(view, notNull) ? 100 : 0);
        }

        // Meter.Initialize / ActivitySource..ctor: Comparison<T> lambdas used to order items.
        public static long ComparisonSort()
        {
            Comparison<string> byLength = (a, b) => a.Length != b.Length ? a.Length - b.Length : Ordinal(a, b);
            Comparison<int> descending = (a, b) => b - a;
            string[] words = { "delta", "be", "alpha", "c", "beta" };
            for (int i = 1; i < words.Length; i++)
                for (int j = i; j > 0 && byLength(words[j - 1], words[j]) > 0; j--)
                {
                    string swap = words[j]; words[j] = words[j - 1]; words[j - 1] = swap;
                }
            int[] numbers = { 3, 9, 1, 7 };
            for (int i = 1; i < numbers.Length; i++)
                for (int j = i; j > 0 && descending(numbers[j - 1], numbers[j]) > 0; j--)
                {
                    int swap = numbers[j]; numbers[j] = numbers[j - 1]; numbers[j - 1] = swap;
                }
            // Each sorted word contributes its first letter's offset from 'a' and its length, in order.
            long order = 0;
            for (int i = 0; i < words.Length; i++) order = order * 100 + (words[i][0] - 'a') * 10 + words[i].Length;
            return order * 10000 + numbers[0] * 1000 + numbers[1] * 100 + numbers[2] * 10 + numbers[3];
        }

        // CounterGroup.OnEventSourceCommand: EventHandler<T> over instance methods, combined in a
        // field-like event, raised, then one handler removed.
        public static int GenericEventHandlers()
        {
            var source = new CounterSource();
            var first = new CounterGroup(source, 1);
            var second = new CounterGroup(source, 2);
            source.Raise(3);
            second.Detach(source);
            source.Raise(4);
            return first.Seen * 1000 + second.Seen;
        }

        // EventHandler<T> over a lambda that reads the sender and the typed arguments.
        public static int GenericEventHandlerLambda()
        {
            int total = 0;
            EventHandler<CommandArgs> handler = (sender, e) => total += e.Command * (sender is string ? 2 : 1);
            handler("s", new CommandArgs(5));
            handler(null, new CommandArgs(7));
            return total;
        }

        // ButtonBase.OnFrameChanged through Action<object, EventArgs>.
        public static int ActionOfEventArgs()
        {
            var button = new FrameButton();
            Action<object, EventArgs> callback = button.Callback();
            callback(button, EventArgs.Empty);
            callback(button, EventArgs.Empty);
            callback(null, new EventArgs());
            return button.Frames;
        }

        // AggregationManager: Object.ReferenceEquals(object, object) bound to
        // Func<Instrument, Instrument, bool> (parameter contravariance), and a method returning string
        // bound to Func<object> (result covariance).
        public static int VariantTargets()
        {
            Func<Instrument, Instrument, bool> same = ReferenceEquals;
            var a = new Instrument("a", 1);
            var b = new Instrument("a", 1);
            Func<object> make = MakeText;
            object made = make();
            return (same(a, a) ? 1 : 0) + (same(a, b) ? 10 : 0) + (same(null, null) ? 100 : 0) +
                (made is string text && text.Length == 4 ? 1000 : 0);
        }

        private static string MakeText() => "text";

        // ManifestBuilder.CreateManifestString / Meter.Initialize: a Comparison over KeyValuePair values.
        public static int ComparisonOfStruct()
        {
            Comparison<KeyValuePair<string, int>> byValue = (a, b) => a.Value - b.Value + (a.Key.Length - b.Key.Length) * 100;
            return byValue(new KeyValuePair<string, int>("a", 1), new KeyValuePair<string, int>("bcd", 30)) * 10 +
                byValue(new KeyValuePair<string, int>("xy", 9), new KeyValuePair<string, int>("z", 4));
        }
    }
}
