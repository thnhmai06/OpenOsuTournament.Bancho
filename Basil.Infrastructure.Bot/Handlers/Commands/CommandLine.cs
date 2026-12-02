using System.Text;

namespace Basil.Infrastructure.Bot.Handlers.Commands;

internal enum ChainOperator : byte
{
	/// <summary><c>;</c>: every side runs.</summary>
	Semicolon,

	/// <summary><c>&amp;&amp;</c>: the right side runs only when the left one succeeded.</summary>
	And
}

internal enum ChainError : byte
{
	None,

	Syntax,

	TooLong,

	TooDeep
}

/// <summary>A part of a message that holds commands: one command, or two parts joined by an operator.</summary>
internal abstract record ChainNode;

/// <summary>One command, as typed, with or without its prefix.</summary>
internal sealed record ChainCommand(string Text) : ChainNode;

/// <summary>Two parts joined by an operator; <paramref name="Grouped"/> when the whole was written in parentheses.</summary>
internal sealed record ChainBranch(ChainNode Left, ChainOperator Operator, ChainNode Right, bool Grouped) : ChainNode;

/// <summary>What reading a message gave: the tree of its commands, or why it is not well formed.</summary>
internal sealed record ChainParse(ChainNode? Root, ChainError Error)
{
	public IEnumerable<ChainCommand> Commands => Root is null ? [] : CommandsOf(Root);

	private static IEnumerable<ChainCommand> CommandsOf(ChainNode node)
	{
		return node switch
		{
			ChainCommand command => [command],
			ChainBranch branch => CommandsOf(branch.Left).Concat(CommandsOf(branch.Right)),
			_ => []
		};
	}
}

/// <summary>Reads a chat message into the commands it holds and how they are chained, and splits one command into words.</summary>
internal static class CommandLine
{
	public const int MaxCommands = 32;

	public const int MaxDepth = 8;

	/// <summary>Reads a message: commands joined by <c>&amp;&amp;</c> and <c>;</c> (same precedence, left to right), with parentheses for clauses.</summary>
	public static ChainParse Parse(string message)
	{
		var parser = new Parser(message);
		return parser.Run();
	}

	private sealed class Parser(string text)
	{
		private int _commands;
		private int _position;

		public ChainParse Run()
		{
			try
			{
				var root = Expression(0);
				return _position == text.Length ? new ChainParse(root, ChainError.None) : Fail(ChainError.Syntax);
			}
			catch (ChainException exception)
			{
				return Fail(exception.Error);
			}
		}

		private static ChainParse Fail(ChainError error)
		{
			return new ChainParse(null, error);
		}

		private ChainNode Expression(int depth)
		{
			var left = Operand(depth);
			while (true)
			{
				SkipSpaces();
				ChainOperator op;
				if (Peek() == ';')
				{
					op = ChainOperator.Semicolon;
					_position++;
				}
				else if (Peek() == '&' && _position + 1 < text.Length && text[_position + 1] == '&')
				{
					op = ChainOperator.And;
					_position += 2;
				}
				else
				{
					return left;
				}

				left = new ChainBranch(left, op, Operand(depth), false);
			}
		}

		private ChainNode Operand(int depth)
		{
			SkipSpaces();
			if (Peek() != '(') return Command(depth);

			if (depth + 1 > MaxDepth) throw new ChainException(ChainError.TooDeep);

			_position++;
			var inner = Expression(depth + 1);
			SkipSpaces();
			if (Peek() != ')') throw new ChainException(ChainError.Syntax);

			_position++;
			return inner is ChainBranch branch ? branch with { Grouped = true } : inner;
		}

		private ChainCommand Command(int depth)
		{
			var start = _position;
			var inQuote = false;
			while (_position < text.Length)
			{
				var c = text[_position];
				if (IsEscape(text, _position))
				{
					_position += 2;
					continue;
				}

				if (c == '"') inQuote = !inQuote;
				else if (!inQuote && (c == ';' || (c == '&' && _position + 1 < text.Length && text[_position + 1] == '&') ||
				                      (c == ')' && depth > 0)))
					break;

				_position++;
			}

			var command = text[start.._position].Trim();
			if (command.Length == 0) throw new ChainException(ChainError.Syntax);
			if (++_commands > MaxCommands) throw new ChainException(ChainError.TooLong);

			return new ChainCommand(command);
		}

		private char Peek()
		{
			return _position < text.Length ? text[_position] : '\0';
		}

		private void SkipSpaces()
		{
			while (_position < text.Length && text[_position] == ' ') _position++;
		}
	}

	private sealed class ChainException(ChainError error) : Exception
	{
		public ChainError Error { get; } = error;
	}

	public static IReadOnlyList<string> Tokenize(string segment)
	{
		var tokens = new List<string>();
		var current = new StringBuilder();
		var inQuote = false;

		for (var i = 0; i < segment.Length; i++)
		{
			var c = segment[i];

			if (IsEscape(segment, i))
			{
				current.Append(segment[++i]);
			}
			else if (c == '"')
			{
				inQuote = !inQuote;
			}
			else if (c == ' ' && !inQuote)
			{
				if (current.Length == 0) continue;
				tokens.Add(current.ToString());
				current.Clear();
			}
			else
			{
				current.Append(c);
			}
		}

		if (current.Length > 0)
			tokens.Add(current.ToString());

		return tokens;
	}

	private static bool IsEscape(string text, int index)
	{
		return text[index] == '\\' && index + 1 < text.Length && text[index + 1] is '"' or '\\';
	}
}