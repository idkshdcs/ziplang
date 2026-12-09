using ZipLang.Runtime;
using System.Globalization;
using System.Diagnostics;

public sealed class ZipLangV03Runtime
{
    public void Execute(
        string source,
        TextReader? input = null,
        TextWriter? output = null,
        CancellationToken cancellationToken = default,
        string fileName = "<memory>")
    {
        ArgumentNullException.ThrowIfNull(source);
        input ??= Console.In;
        output ??= Console.Out;
        var tokens = ZipLangLexer.Tokenize(source, fileName);
        var analysis = new ZipLangSemanticAnalyzer().Analyze(tokens, fileName, requireExplicitTypes: true);
        if (!analysis.Success)
            throw new InvalidOperationException(string.Join(Environment.NewLine, analysis.Diagnostics));
        var program = new Parser(tokens, fileName).ParseProgram();
        var variables = new Dictionary<string, object?>(StringComparer.Ordinal);
        var fullFileName = fileName == "<memory>"
            ? Path.Combine(Directory.GetCurrentDirectory(), "<memory>")
            : Path.GetFullPath(fileName);
        var projectRoot = Path.GetDirectoryName(fullFileName) ?? Directory.GetCurrentDirectory();
        var loadedModules = new HashSet<string>(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var loadingModules = new HashSet<string>(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        loadedModules.Add(fullFileName);
        loadingModules.Add(fullFileName);
        try
        {
            ExecuteStatements(program, variables, input, output, cancellationToken,
                projectRoot, fullFileName, loadedModules, loadingModules);
        }
        finally
        {
            loadingModules.Remove(fullFileName);
        }
    }

    private static void ExecuteStatements(
        IReadOnlyList<Statement> statements,
        Dictionary<string, object?> variables,
        TextReader input,
        TextWriter output,
        CancellationToken cancellationToken,
        string projectRoot,
        string currentFile,
        HashSet<string> loadedModules,
        HashSet<string> loadingModules)
    {
        foreach (var statement in statements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (statement)
            {
                case Assign assign:
                {
                    var assignedValue = Evaluate(assign.Value, variables, input, output, cancellationToken);
                    if (!MatchesType(assign.Type, assignedValue))
                        throw new InvalidOperationException(
                            $"Type error: '{assign.Name}-ru' expects {assign.Type}, received {GetTypeName(assignedValue)}.");
                    variables[assign.Name] = assignedValue;
                    break;
                }
                case ForeignCode foreign:
                    ExecuteForeign(foreign.Language, foreign.Code, output, cancellationToken, projectRoot);
                    break;
                case CallStatement call:
                    _ = Evaluate(call.Call, variables, input, output, cancellationToken);
                    break;
                case Conditional conditional:
                    var condition = IsTrue(Evaluate(conditional.Condition, variables, input, output, cancellationToken));
                    ExecuteStatements(condition ? conditional.Then : conditional.Else, variables, input, output,
                        cancellationToken, projectRoot, currentFile, loadedModules, loadingModules);
                    break;
                case Repeat repeat:
                    for (var index = repeat.Start; ; index++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        ExecuteStatements(repeat.Body, variables, input, output, cancellationToken,
                            projectRoot, currentFile, loadedModules, loadingModules);
                        if (index == repeat.End) break;
                    }
                    break;
                case LoadModule load:
                    ExecuteModule(load.Path, variables, input, output, cancellationToken,
                        projectRoot, currentFile, loadedModules, loadingModules);
                    break;
            }
        }
    }

    private static void ExecuteModule(
        string relativePath,
        Dictionary<string, object?> variables,
        TextReader input,
        TextWriter output,
        CancellationToken cancellationToken,
        string projectRoot,
        string currentFile,
        HashSet<string> loadedModules,
        HashSet<string> loadingModules)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Path.IsPathRooted(relativePath) || !Path.GetExtension(relativePath).Equals(".zl", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("ru accepts only a relative .zl module path.");

        var currentDirectory = Path.GetDirectoryName(currentFile) ?? projectRoot;
        var modulePath = ZipLangPathGuard.EnsureWithinRoot(projectRoot, Path.Combine(currentDirectory, relativePath));
        if (!File.Exists(modulePath))
            throw new FileNotFoundException($"ZipLang module was not found: {relativePath}", modulePath);
        if (loadedModules.Contains(modulePath))
            return;
        if (loadingModules.Contains(modulePath))
            throw new InvalidOperationException($"Module cycle detected while loading '{relativePath}'.");
        if (loadedModules.Count - 1 >= 128)
            throw new InvalidOperationException("A v0.3 program cannot load more than 128 modules.");
        if (new FileInfo(modulePath).Length > 2 * 1024 * 1024)
            throw new InvalidOperationException("ZipLang module exceeds the 2 MiB source limit.");

        loadingModules.Add(modulePath);
        try
        {
            using var moduleMonitor = new ZipLangSourceMonitor(modulePath);
            using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken, moduleMonitor.Token);
            var moduleToken = linkedCancellation.Token;
            var moduleSource = File.ReadAllText(modulePath);
            moduleToken.ThrowIfCancellationRequested();
            var moduleTokens = ZipLangLexer.Tokenize(moduleSource, modulePath);
            var analysis = new ZipLangSemanticAnalyzer().Analyze(moduleTokens, modulePath, requireExplicitTypes: true);
            if (!analysis.Success)
                throw new InvalidOperationException(string.Join(Environment.NewLine, analysis.Diagnostics));
            var moduleProgram = new Parser(moduleTokens, modulePath).ParseProgram();
            ExecuteStatements(moduleProgram, variables, input, output, moduleToken,
                projectRoot, modulePath, loadedModules, loadingModules);
            moduleToken.ThrowIfCancellationRequested();
            loadedModules.Add(modulePath);
        }
        finally
        {
            loadingModules.Remove(modulePath);
        }
    }

    private static bool MatchesType(string type, object? value) => type switch
    {
        "any" => true,
        "number" => value is double or int or long,
        "string" => value is string,
        "boolean" => value is bool,
        _ => false
    };

    private static string GetTypeName(object? value) => value switch
    {
        double or int or long => "number",
        string => "string",
        bool => "boolean",
        null => "null",
        _ => value.GetType().Name
    };

    private static void ExecuteForeign(
        string language, string code, TextWriter output, CancellationToken cancellationToken, string workingDirectory)
    {
        if (language != "python")
            throw new InvalidOperationException(
                $"Doeakland adapter '{language}' is registered as metadata only; this ZipLang runtime currently executes Python adapters.");

        var adapter = DoeaklandLanguageRegistry.LoadPython(workingDirectory);
        ExecutePython(code, output, cancellationToken, workingDirectory, adapter);
    }

    private static void ExecutePython(
        string code, TextWriter output, CancellationToken cancellationToken, string workingDirectory,
        DoeaklandPythonAdapter adapter)
    {
        if (code.Length > 64 * 1024)
            throw new InvalidOperationException("Python code snippets are limited to 64 KiB.");

        var executables = adapter.Executables;
        Process? process = null;
        System.ComponentModel.Win32Exception? startError = null;
        foreach (var executable in executables)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add(code);
            var candidate = new Process { StartInfo = startInfo };
            try
            {
                if (candidate.Start())
                {
                    process = candidate;
                    break;
                }
                candidate.Dispose();
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                startError = ex;
                candidate.Dispose();
            }
        }

        if (process is null)
            throw new InvalidOperationException(
                "Python runtime was not found. Install Python and add python/python3 to PATH; ZipLang does not download runtimes automatically.",
                startError);

        using var runningProcess = process;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(adapter.TimeoutSeconds));
        var stdoutTask = ReadBoundedAsync(process.StandardOutput, 1024 * 1024, timeout.Token);
        var stderrTask = ReadBoundedAsync(process.StandardError, 1024 * 1024, timeout.Token);
        var exitTask = process.WaitForExitAsync(timeout.Token);
        try
        {
            var firstCompleted = Task.WhenAny(exitTask, stdoutTask, stderrTask).GetAwaiter().GetResult();
            if (firstCompleted != exitTask)
                firstCompleted.GetAwaiter().GetResult();

            exitTask.GetAwaiter().GetResult();
            var stdout = stdoutTask.GetAwaiter().GetResult();
            var stderr = stderrTask.GetAwaiter().GetResult();
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Python exited with code {process.ExitCode}: {stderr.Trim()}");
            output.Write(stdout);
            if (!string.IsNullOrWhiteSpace(stderr))
                output.Write(stderr);
        }
        catch (OperationCanceledException)
        {
            TryKillProcessTree(process);
            ObserveProcessTasks(exitTask, stdoutTask, stderrTask);
            if (cancellationToken.IsCancellationRequested)
                throw;
            throw new TimeoutException($"Python code exceeded Doeakland's {adapter.TimeoutSeconds}-second execution limit (source: {adapter.SourceRepository}, branch: {adapter.SourceBranchUrl}).");
        }
        catch
        {
            TryKillProcessTree(process);
            ObserveProcessTasks(exitTask, stdoutTask, stderrTask);
            throw;
        }
    }

    private static async Task<string> ReadBoundedAsync(
        StreamReader reader, int maxBytes, CancellationToken cancellationToken)
    {
        var builder = new System.Text.StringBuilder();
        var buffer = new char[8192];
        var totalBytes = 0;
        while (true)
        {
            var count = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (count == 0)
                return builder.ToString();

            totalBytes += System.Text.Encoding.UTF8.GetByteCount(buffer, 0, count);
            if (totalBytes > maxBytes)
                throw new InvalidOperationException("Python stdout/stderr exceeded the 1 MiB per-stream UTF-8 output limit.");
            builder.Append(buffer, 0, count);
        }
    }

    private static void ObserveProcessTasks(params Task[] tasks)
    {
        try { Task.WhenAll(tasks).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { }
        catch (InvalidOperationException) { }
        catch (System.IO.IOException) { }
        catch (ObjectDisposedException) { }
    }

    private static void TryKillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
        }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    private static object? Evaluate(
        Expression expression,
        Dictionary<string, object?> variables,
        TextReader input,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return expression switch
        {
            Literal literal => literal.Value,
            Variable variable => variables.TryGetValue(variable.Name, out var value)
                ? value
                : throw new InvalidOperationException($"Variable '{variable.Name}-ru' has not been declared."),
            Unary unary => unary.Operator == "!" ? !IsTrue(Evaluate(unary.Operand, variables, input, output, cancellationToken))
                : -ToNumber(Evaluate(unary.Operand, variables, input, output, cancellationToken)),
            Binary binary => EvaluateBinary(binary, variables, input, output, cancellationToken),
            Call call when call.Name == "input" => PrintInput(call, variables, input, output, cancellationToken),
            Call call when call.Name == "output" => ReadOutput(call, variables, input, output, cancellationToken),
            _ => throw new InvalidOperationException("Unsupported ZipLang expression.")
        };
    }

    private static object? PrintInput(
        Call call, Dictionary<string, object?> variables, TextReader input, TextWriter output, CancellationToken token)
    {
        var value = call.Arguments.Count == 0 ? "" : Format(Evaluate(call.Arguments[0], variables, input, output, token));
        output.WriteLine(value);
        return null;
    }

    private static object? ReadOutput(
        Call call, Dictionary<string, object?> variables, TextReader input, TextWriter output, CancellationToken token)
    {
        var prompt = call.Arguments.Count == 0 ? "" : Format(Evaluate(call.Arguments[0], variables, input, output, token));
        output.Write(prompt);
        return input.ReadLine() ?? "";
    }

    private static object? EvaluateBinary(
        Binary binary, Dictionary<string, object?> variables, TextReader input, TextWriter output, CancellationToken token)
    {
        var left = Evaluate(binary.Left, variables, input, output, token);
        if (binary.Operator == "&&" && !IsTrue(left)) return false;
        if (binary.Operator == "||" && IsTrue(left)) return true;
        var right = Evaluate(binary.Right, variables, input, output, token);
        return binary.Operator switch
        {
            "+" when left is string || right is string => Format(left) + Format(right),
            "+" => ToNumber(left) + ToNumber(right),
            "-" => ToNumber(left) - ToNumber(right),
            "*" => ToNumber(left) * ToNumber(right),
            "/" => ToNumber(left) / ToNumber(right),
            ">" => ToNumber(left) > ToNumber(right),
            "<" => ToNumber(left) < ToNumber(right),
            ">=" => ToNumber(left) >= ToNumber(right),
            "<=" => ToNumber(left) <= ToNumber(right),
            "=" or "==" => Equals(left, right) || (IsNumeric(left) && IsNumeric(right) && ToNumber(left) == ToNumber(right)),
            "!=" => !Equals(left, right),
            "&&" => IsTrue(left) && IsTrue(right),
            "||" => IsTrue(left) || IsTrue(right),
            _ => throw new InvalidOperationException($"Unknown operator '{binary.Operator}'.")
        };
    }

    private static bool IsNumeric(object? value) => value is double or int or long;
    private static double ToNumber(object? value) => value switch
    {
        double number => number,
        int number => number,
        long number => number,
        _ => double.Parse(Format(value), CultureInfo.InvariantCulture)
    };
    private static bool IsTrue(object? value) => value switch
    {
        bool boolean => boolean,
        null => false,
        string text => text.Length > 0,
        _ => ToNumber(value) != 0
    };
    private static string Format(object? value) => value switch
    {
        null => "",
        bool boolean => boolean ? "true" : "false",
        double number => number.ToString(CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
    };

    private abstract record Statement;
    private sealed record Assign(string Name, string Type, Expression Value) : Statement;
    private sealed record CallStatement(Call Call) : Statement;
    private sealed record ForeignCode(string Language, string Code) : Statement;
    private sealed record LoadModule(string Path) : Statement;
    private sealed record Conditional(Expression Condition, IReadOnlyList<Statement> Then, IReadOnlyList<Statement> Else) : Statement;
    private sealed record Repeat(int Start, int End, IReadOnlyList<Statement> Body) : Statement;
    private abstract record Expression;
    private sealed record Literal(object? Value) : Expression;
    private sealed record Variable(string Name) : Expression;
    private sealed record Unary(string Operator, Expression Operand) : Expression;
    private sealed record Binary(Expression Left, string Operator, Expression Right) : Expression;
    private sealed record Call(string Name, IReadOnlyList<Expression> Arguments) : Expression;

    private sealed class Parser(IReadOnlyList<ZipLangToken> tokens, string fileName)
    {
        private readonly string _fileName = string.IsNullOrWhiteSpace(fileName) ? "<memory>" : fileName;
        private int _position;
        private ZipLangToken Current => tokens[Math.Min(_position, tokens.Count - 1)];
        private bool AtEnd => Current.Kind == ZipLangTokenKind.EndOfFile;

        public IReadOnlyList<Statement> ParseProgram()
        {
            var statements = ParseStatements(stopAtBrace: false);
            if (!AtEnd) Throw("Unexpected trailing token.");
            return statements;
        }

        private List<Statement> ParseStatements(bool stopAtBrace)
        {
            var statements = new List<Statement>();
            SkipNewLines();
            while (!AtEnd && !(stopAtBrace && Current.Kind == ZipLangTokenKind.RightBrace))
            {
                statements.Add(ParseStatement());
                if (Current.Kind is not (
                    ZipLangTokenKind.NewLine or ZipLangTokenKind.Indent or
                    ZipLangTokenKind.Dedent or ZipLangTokenKind.RightBrace or
                    ZipLangTokenKind.EndOfFile))
                    Throw("Expected the end of a statement.");
                SkipNewLines();
            }
            return statements;
        }

        private Statement ParseStatement()
        {
            if (Current.Kind != ZipLangTokenKind.Identifier) Throw("Expected a ZipLang statement.");
            var name = Current.Value;
            if (name.EndsWith("-ru", StringComparison.Ordinal) &&
                (Peek(1).Kind == ZipLangTokenKind.Colon || Peek(1).Kind == ZipLangTokenKind.Equals))
            {
                Advance();
                string type;
                if (Match(ZipLangTokenKind.Colon, out _))
                {
                    if (Current.Kind != ZipLangTokenKind.Identifier)
                        Throw("Expected an explicit variable type after ':'.");
                    type = Advance().Value;
                    if (type is not ("number" or "string" or "boolean" or "any"))
                        Throw($"Unsupported variable type '{type}'. Use number, string, boolean, or any.");
                    Consume(ZipLangTokenKind.Equals, "Expected '=' after variable type.");
                }
                else
                {
                    Throw("Variable declarations require an explicit type, e.g. age-ru: number = 18.");
                    type = "any";
                }
                return new Assign(name[..^3], type, ParseExpression());
            }

            if (name == "calcutol")
            {
                Advance();
                Consume(ZipLangTokenKind.Colon, "Expected ':language' after calcutol.");
                if (Current.Kind != ZipLangTokenKind.Identifier)
                    Throw("Expected a language name after calcutol:.");
                var language = Advance().Value;
                var call = ParseCallAfterName(language);
                if (call.Arguments.Count != 1)
                    Throw("calcutol:python expects one string or multiline-string code argument.");
                var code = (call.Arguments[0] as Literal)?.Value as string;
                if (code is null)
                    throw new ZipLangParseException(_fileName, Current.StartLine, Current.StartColumn,
                        "calcutol:python expects one string or multiline-string code argument.");
                return new ForeignCode(language, code);
            }

            if (name == "input" || name == "output")
            {
                var call = ParseCall();
                return new CallStatement(call);
            }

            if (name == "ru")
            {
                Advance();
                var call = ParseCallAfterName(name);
                if (call.Arguments.Count != 1)
                    Throw("ru syntax is ru(\"relative/module.zl\").");
                var modulePath = (call.Arguments[0] as Literal)?.Value as string;
                if (modulePath is null)
                    throw new ZipLangParseException(_fileName, Current.StartLine, Current.StartColumn,
                        "ru syntax is ru(\"relative/module.zl\").");
                return new LoadModule(modulePath);
            }

            if (name == "re")
            {
                Advance();
                var condition = ParseParenthesizedExpression();
                var then = ParseBlock();
                SkipNewLines();
                IReadOnlyList<Statement> otherwise = [];
                if (IsWord("rit"))
                {
                    Advance();
                    otherwise = ParseBlock();
                }
                return new Conditional(condition, then, otherwise);
            }

            if (name == "rep")
            {
                Advance();
                var body = ParseBlock();
                Consume(ZipLangTokenKind.RepTerminator, "Expected ':}' after rep block.");
                ConsumeWord("riot");
                var start = ReadInteger();
                Consume(ZipLangTokenKind.Arrow, "Expected '->' in riot range.");
                var end = ReadInteger();
                if (end < start) Throw("riot end must be greater than or equal to start.");
                return new Repeat(start, end, body);
            }

            Throw($"Unknown statement '{name}'.");
            throw new InvalidOperationException("Unreachable parser state.");
        }

        private Expression ParseParenthesizedExpression()
        {
            Consume(ZipLangTokenKind.LeftParen, "Expected '(' after re.");
            var expression = ParseExpression();
            Consume(ZipLangTokenKind.RightParen, "Expected ')' after condition.");
            return expression;
        }

        private IReadOnlyList<Statement> ParseBlock()
        {
            Consume(ZipLangTokenKind.LeftBrace, "Expected '{' to open a block.");
            SkipNewLines();
            var statements = ParseStatements(stopAtBrace: true);
            Consume(ZipLangTokenKind.RightBrace, "Expected '}' to close a block.");
            return statements;
        }

        private Expression ParseExpression(int minimumPrecedence = 0)
        {
            Expression left;
            if (Match(ZipLangTokenKind.Bang, out _))
                left = new Unary("!", ParseExpression(7));
            else if (Match(ZipLangTokenKind.Minus, out _))
                left = new Unary("-", ParseExpression(7));
            else if (Match(ZipLangTokenKind.LeftParen, out _))
            {
                left = ParseExpression();
                Consume(ZipLangTokenKind.RightParen, "Expected ')'.");
            }
            else if (Current.Kind == ZipLangTokenKind.Number)
            {
                var token = Advance();
                left = new Literal(double.Parse(token.Value, CultureInfo.InvariantCulture));
            }
            else if (Current.Kind is ZipLangTokenKind.String or ZipLangTokenKind.MultilineString)
                left = new Literal(Advance().Value);
            else if (Current.Kind == ZipLangTokenKind.Identifier)
            {
                var token = Advance();
                if (token.Value is "true" or "True") left = new Literal(true);
                else if (token.Value is "false" or "False") left = new Literal(false);
                else if (Current.Kind == ZipLangTokenKind.LeftParen)
                    left = ParseCallAfterName(token.Value);
                else if (token.Value.EndsWith("-ru", StringComparison.Ordinal))
                    left = new Variable(token.Value[..^3]);
                else throw new ZipLangParseException("<v0.3>", token.StartLine, token.StartColumn,
                    $"Variable reference '{token.Value}' must end with -ru.");
            }
            else
            {
                Throw("Expected an expression.");
                throw new InvalidOperationException("Unreachable expression.");
            }

            while (TryGetOperator(Current.Kind, out var op, out var precedence) && precedence >= minimumPrecedence)
            {
                Advance();
                var right = ParseExpression(precedence + 1);
                left = new Binary(left, op, right);
            }
            return left;
        }

        private Call ParseCall()
        {
            var name = Advance().Value;
            return ParseCallAfterName(name);
        }

        private Call ParseCallAfterName(string name)
        {
            Consume(ZipLangTokenKind.LeftParen, "Expected '(' after function name.");
            var arguments = new List<Expression>();
            if (Current.Kind != ZipLangTokenKind.RightParen)
            {
                do { arguments.Add(ParseExpression()); }
                while (Match(ZipLangTokenKind.Comma, out _));
            }
            Consume(ZipLangTokenKind.RightParen, "Expected ')' after function arguments.");
            return new Call(name, arguments);
        }

        private int ReadInteger()
        {
            if (Current.Kind != ZipLangTokenKind.Number)
                Throw("riot bounds must be integer numbers.");
            if (!int.TryParse(Current.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                Throw("riot bounds must be integer numbers.");
            Advance();
            return value;
        }

        private void ConsumeWord(string word)
        {
            if (!IsWord(word)) Throw($"Expected '{word}'.");
            Advance();
        }
        private bool IsWord(string word) => Current.Kind == ZipLangTokenKind.Identifier && Current.Value == word;
        private ZipLangToken Peek(int offset) => tokens[Math.Min(_position + offset, tokens.Count - 1)];
        private ZipLangToken Advance() { var token = Current; if (!AtEnd) _position++; return token; }
        private bool Match(ZipLangTokenKind kind, out ZipLangToken token)
        {
            if (Current.Kind == kind) { token = Advance(); return true; }
            token = Current; return false;
        }
        private void Consume(ZipLangTokenKind kind, string message)
        {
            if (!Match(kind, out _)) Throw(message);
        }
        private void SkipNewLines()
        {
            while (Current.Kind is ZipLangTokenKind.NewLine or ZipLangTokenKind.Indent or ZipLangTokenKind.Dedent)
                Advance();
        }
        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private void Throw(string message) => ThrowAt(Current, message);

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private void ThrowAt(ZipLangToken token, string message) =>
            throw new ZipLangParseException(_fileName, token.StartLine, token.StartColumn, message);
        private static bool TryGetOperator(ZipLangTokenKind kind, out string op, out int precedence)
        {
            (op, precedence) = kind switch
            {
                ZipLangTokenKind.OrOr => ("||", 1),
                ZipLangTokenKind.AndAnd => ("&&", 2),
                ZipLangTokenKind.Equals or ZipLangTokenKind.EqualEqual or ZipLangTokenKind.BangEqual => (kind == ZipLangTokenKind.BangEqual ? "!=" : "=", 3),
                ZipLangTokenKind.Less => ("<", 4),
                ZipLangTokenKind.Greater => (">", 4),
                ZipLangTokenKind.LessEqual => ("<=", 4),
                ZipLangTokenKind.GreaterEqual => (">=", 4),
                ZipLangTokenKind.Plus => ("+", 5),
                ZipLangTokenKind.Minus => ("-", 5),
                ZipLangTokenKind.Star => ("*", 6),
                ZipLangTokenKind.Slash => ("/", 6),
                _ => ("", -1)
            };
            return precedence >= 0;
        }
    }
}
