using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;

namespace DiIiS_NA.GameServer.MessageSystem
{
	public class ScriptedAttributeInitializerError : Exception
	{
		public ScriptedAttributeInitializerError() { }
		public ScriptedAttributeInitializerError(string message) : base(message) { }
	}

	public class ScriptedAttributeInitializer
	{
		public static int Pin(int a, int b, int c) => b > a ? b : (a > c ? c : a);
		public static float Pin(float a, float b, float c) => b > a ? b : (a > c ? c : a);

		private static readonly MethodInfo PinIntMethod = typeof(ScriptedAttributeInitializer).GetMethod(nameof(Pin), new[] { typeof(int), typeof(int), typeof(int) })!;
		private static readonly MethodInfo PinFloatMethod = typeof(ScriptedAttributeInitializer).GetMethod(nameof(Pin), new[] { typeof(float), typeof(float), typeof(float) })!;
		private static readonly MethodInfo MathFloorMethod = typeof(Math).GetMethod(nameof(Math.Floor), new[] { typeof(double) })!;
		private static readonly MethodInfo MathMaxIntMethod = typeof(Math).GetMethod(nameof(Math.Max), new[] { typeof(int), typeof(int) })!;
		private static readonly MethodInfo MathMaxFloatMethod = typeof(Math).GetMethod(nameof(Math.Max), new[] { typeof(float), typeof(float) })!;
		private static readonly MethodInfo MathMinIntMethod = typeof(Math).GetMethod(nameof(Math.Min), new[] { typeof(int), typeof(int) })!;
		private static readonly MethodInfo MathMinFloatMethod = typeof(Math).GetMethod(nameof(Math.Min), new[] { typeof(float), typeof(float) })!;

		private static readonly MethodInfo GetIntMethod = typeof(GameAttributeMap).GetProperty("Item", typeof(int), new[] { typeof(GameAttributeI), typeof(int?) })!.GetMethod!;
		private static readonly MethodInfo GetFloatMethod = typeof(GameAttributeMap).GetProperty("Item", typeof(float), new[] { typeof(GameAttributeF), typeof(int?) })!.GetMethod!;
		private static readonly MethodInfo GetBoolMethod = typeof(GameAttributeMap).GetProperty("Item", typeof(bool), new[] { typeof(GameAttributeB), typeof(int?) })!.GetMethod!;

		private static readonly MethodInfo RawGetIntMethod = typeof(GameAttributeMap).GetMethod(nameof(GameAttributeMap._RawGetAttribute), new[] { typeof(GameAttributeI), typeof(int?) })!;
		private static readonly MethodInfo RawGetFloatMethod = typeof(GameAttributeMap).GetMethod(nameof(GameAttributeMap._RawGetAttribute), new[] { typeof(GameAttributeF), typeof(int?) })!;
		private static readonly MethodInfo RawGetBoolMethod = typeof(GameAttributeMap).GetMethod(nameof(GameAttributeMap._RawGetAttribute), new[] { typeof(GameAttributeB), typeof(int?) })!;

		private static readonly ConstructorInfo ValueIntCtor = typeof(GameAttributeValue).GetConstructor(new[] { typeof(int) })!;
		private static readonly ConstructorInfo ValueFloatCtor = typeof(GameAttributeValue).GetConstructor(new[] { typeof(float) })!;

		public static void ProcessAttributes(ICollection<GameAttribute> attributes)
		{
			var lookup = attributes.ToDictionary(attr => attr.Name);
			var mapParam = Expression.Parameter(typeof(GameAttributeMap), "_map");
			var keyParam = Expression.Parameter(typeof(int?), "_key");

			foreach (var attr in attributes.Where(a => !string.IsNullOrEmpty(a.Script)))
			{
				attr.ScriptedAndSettable = false;
				var parser = new Parser(attr, lookup, mapParam, keyParam);
				var body = parser.ParseExpression();
				var targetType = attr is GameAttributeF ? typeof(float) : typeof(int);
				var converted = EnsureType(body, targetType);
				var ctor = attr is GameAttributeF ? ValueFloatCtor : ValueIntCtor;
				var lambda = Expression.Lambda<Func<GameAttributeMap, int?, GameAttributeValue>>(
					Expression.New(ctor, converted),
					mapParam,
					keyParam);
				attr.ScriptFunc = lambda.Compile();
			}
		}

		private static Expression EnsureType(Expression expr, Type target)
		{
			if (expr.Type == target) return expr;
			if (expr.Type == typeof(bool) && target == typeof(int))
				return Expression.Condition(expr, Expression.Constant(1), Expression.Constant(0));
			if (expr.Type == typeof(bool) && target == typeof(float))
				return Expression.Condition(expr, Expression.Constant(1f), Expression.Constant(0f));
			return Expression.Convert(expr, target);
		}

		private static Expression ToBool(Expression expr)
		{
			if (expr.Type == typeof(bool)) return expr;
			if (expr.Type == typeof(int)) return Expression.GreaterThan(expr, Expression.Constant(0));
			if (expr.Type == typeof(float)) return Expression.GreaterThan(expr, Expression.Constant(0f));
			throw new ScriptedAttributeInitializerError($"Cannot convert {expr.Type.Name} to bool in attribute script.");
		}

		private static (Expression Left, Expression Right) PromoteNumeric(Expression left, Expression right)
		{
			if (left.Type == typeof(bool)) left = EnsureType(left, typeof(int));
			if (right.Type == typeof(bool)) right = EnsureType(right, typeof(int));
			if (left.Type == typeof(float) || right.Type == typeof(float))
				return (EnsureType(left, typeof(float)), EnsureType(right, typeof(float)));
			return (EnsureType(left, typeof(int)), EnsureType(right, typeof(int)));
		}

		private sealed class Parser
		{
			private readonly GameAttribute _owner;
			private readonly Dictionary<string, GameAttribute> _lookup;
			private readonly ParameterExpression _map;
			private readonly ParameterExpression _key;
			private readonly string _src;
			private int _pos;

			public Parser(GameAttribute owner, Dictionary<string, GameAttribute> lookup, ParameterExpression map, ParameterExpression key)
			{
				_owner = owner;
				_lookup = lookup;
				_map = map;
				_key = key;
				_src = owner.Script;
			}

			public Expression ParseExpression()
			{
				var expr = ParseTernary();
				SkipWs();
				if (_pos < _src.Length)
					throw new ScriptedAttributeInitializerError($"Unexpected token at pos {_pos} in '{_owner.Name}': '{_src[_pos..]}'");
				return expr;
			}

			private Expression ParseTernary()
			{
				var cond = ParseComparison();
				SkipWs();
				if (Match('?'))
				{
					var whenTrue = ParseTernary();
					SkipWs();
					Expect(':');
					var whenFalse = ParseTernary();
					var (t, f) = PromoteNumeric(whenTrue, whenFalse);
					return Expression.Condition(ToBool(cond), t, f);
				}
				return cond;
			}

			private Expression ParseComparison()
			{
				var left = ParseAdditive();
				SkipWs();
				if (MatchStr(">=")) { var (l, r) = PromoteNumeric(left, ParseAdditive()); return Expression.GreaterThanOrEqual(l, r); }
				if (MatchStr("<=")) { var (l, r) = PromoteNumeric(left, ParseAdditive()); return Expression.LessThanOrEqual(l, r); }
				if (MatchStr("==")) { var (l, r) = PromoteNumeric(left, ParseAdditive()); return Expression.Equal(l, r); }
				if (MatchStr("!=")) { var (l, r) = PromoteNumeric(left, ParseAdditive()); return Expression.NotEqual(l, r); }
				if (Match('>')) { var (l, r) = PromoteNumeric(left, ParseAdditive()); return Expression.GreaterThan(l, r); }
				if (Match('<')) { var (l, r) = PromoteNumeric(left, ParseAdditive()); return Expression.LessThan(l, r); }
				return left;
			}

			private Expression ParseAdditive()
			{
				var left = ParseMultiplicative();
				while (true)
				{
					SkipWs();
					if (Match('+')) { var (l, r) = PromoteNumeric(left, ParseMultiplicative()); left = Expression.Add(l, r); }
					else if (Match('-')) { var (l, r) = PromoteNumeric(left, ParseMultiplicative()); left = Expression.Subtract(l, r); }
					else return left;
				}
			}

			private Expression ParseMultiplicative()
			{
				var left = ParseUnary();
				while (true)
				{
					SkipWs();
					if (Match('*')) { var (l, r) = PromoteNumeric(left, ParseUnary()); left = Expression.Multiply(l, r); }
					else if (Match('/')) { var (l, r) = PromoteNumeric(left, ParseUnary()); left = Expression.Divide(l, r); }
					else return left;
				}
			}

			private Expression ParseUnary()
			{
				SkipWs();
				if (Match('-'))
				{
					var operand = ParseUnary();
					if (operand.Type == typeof(bool)) operand = EnsureType(operand, typeof(int));
					return Expression.Negate(operand);
				}
				return ParsePrimary();
			}

			private Expression ParsePrimary()
			{
				SkipWs();
				if (_pos >= _src.Length)
					throw new ScriptedAttributeInitializerError($"Unexpected end of script for '{_owner.Name}'.");

				if (Match('('))
				{
					var inner = ParseTernary();
					SkipWs();
					Expect(')');
					return inner;
				}

				if (char.IsDigit(_src[_pos]) || _src[_pos] == '.')
					return ParseNumber();

				var ident = ReadIdent();
				SkipWs();
				if (Match('('))
					return ParseCall(ident);

				return ParseAttributeReference(ident);
			}

			private Expression ParseNumber()
			{
				var start = _pos;
				var isFloat = false;
				while (_pos < _src.Length && (char.IsDigit(_src[_pos]) || _src[_pos] == '.'))
				{
					if (_src[_pos] == '.') isFloat = true;
					_pos++;
				}
				var raw = _src[start.._pos];
				if (_pos < _src.Length && (_src[_pos] == 'f' || _src[_pos] == 'F'))
				{
					isFloat = true;
					_pos++;
				}
				return isFloat
					? Expression.Constant(float.Parse(raw, CultureInfo.InvariantCulture))
					: Expression.Constant(int.Parse(raw, CultureInfo.InvariantCulture));
			}

			private Expression ParseCall(string name)
			{
				var args = new List<Expression>();
				SkipWs();
				if (!Match(')'))
				{
					do { args.Add(ParseTernary()); SkipWs(); }
					while (Match(','));
					Expect(')');
				}

				if (name.Equals("floor", StringComparison.OrdinalIgnoreCase) && args.Count == 1)
					return Expression.Convert(Expression.Call(MathFloorMethod, EnsureType(args[0], typeof(double))), typeof(float));

				if (name.Equals("max", StringComparison.OrdinalIgnoreCase) && args.Count == 2)
				{
					var (l, r) = PromoteNumeric(args[0], args[1]);
					return Expression.Call(l.Type == typeof(float) ? MathMaxFloatMethod : MathMaxIntMethod, l, r);
				}

				if (name.Equals("min", StringComparison.OrdinalIgnoreCase) && args.Count == 2)
				{
					var (l, r) = PromoteNumeric(args[0], args[1]);
					return Expression.Call(l.Type == typeof(float) ? MathMinFloatMethod : MathMinIntMethod, l, r);
				}

				if (name.Equals("pin", StringComparison.OrdinalIgnoreCase) && args.Count == 3)
				{
					var anyFloat = args.Any(a => a.Type == typeof(float));
					var type = anyFloat ? typeof(float) : typeof(int);
					var method = anyFloat ? PinFloatMethod : PinIntMethod;
					return Expression.Call(method, EnsureType(args[0], type), EnsureType(args[1], type), EnsureType(args[2], type));
				}

				throw new ScriptedAttributeInitializerError($"Unsupported function '{name}' ({args.Count} args) in '{_owner.Name}'.");
			}

			private Expression ParseAttributeReference(string ident)
			{
				if (!_lookup.TryGetValue(ident, out var identifier))
					throw new ScriptedAttributeInitializerError($"Invalid identifier '{ident}' in '{_owner.Name}'.");

				var isRaw = false;
				if (_pos < _src.Length && _src[_pos] == '.')
				{
					_pos++;
					var member = ReadIdent();
					if (member != "Agg")
						throw new ScriptedAttributeInitializerError($"Unsupported qualifier '.{member}' in '{_owner.Name}'.");
					isRaw = true;
				}

				int? explicitKey = null;
				var usesExplicitKey = false;
				if (_pos < _src.Length && _src[_pos] == '#')
				{
					_pos++;
					var keyName = ReadIdent();
					explicitKey = keyName.ToUpperInvariant() switch
					{
						"NONE" => null,
						"PHYSICAL" => 0,
						"FIRE" => 1,
						"LIGHTNING" => 2,
						"COLD" => 3,
						"POISON" => 4,
						"ARCANE" => 5,
						"HOLY" => 6,
						_ => throw new ScriptedAttributeInitializerError($"Invalid attribute key '#{keyName}' in '{_owner.Name}'.")
					};
					usesExplicitKey = true;
				}
				else
				{
					_owner.ScriptUsesKey = true;
				}

				Expression keyExpr = usesExplicitKey ? Expression.Constant(explicitKey, typeof(int?)) : _key;
				if (isRaw)
				{
					_owner.ScriptedAndSettable = true;
					return CallMapMethod(identifier, keyExpr, raw: true);
				}

				identifier.Dependents ??= new List<GameAttributeDependency>();
				identifier.Dependents.Add(new GameAttributeDependency(_owner, explicitKey, usesExplicitKey, false));
				return CallMapMethod(identifier, keyExpr, raw: false);
			}

			private Expression CallMapMethod(GameAttribute identifier, Expression keyExpr, bool raw)
			{
				var method = identifier switch
				{
					GameAttributeI => raw ? RawGetIntMethod : GetIntMethod,
					GameAttributeF => raw ? RawGetFloatMethod : GetFloatMethod,
					GameAttributeB => raw ? RawGetBoolMethod : GetBoolMethod,
					_ => throw new ScriptedAttributeInitializerError($"Unsupported attribute type for '{identifier.Name}'.")
				};
				return Expression.Call(_map, method, Expression.Constant(identifier, identifier.GetType()), keyExpr);
			}

			private string ReadIdent()
			{
				SkipWs();
				var start = _pos;
				while (_pos < _src.Length && (char.IsLetterOrDigit(_src[_pos]) || _src[_pos] == '_'))
					_pos++;
				if (_pos == start)
					throw new ScriptedAttributeInitializerError($"Expected identifier at pos {_pos} in '{_owner.Name}'.");
				return _src[start.._pos];
			}

			private void SkipWs() { while (_pos < _src.Length && char.IsWhiteSpace(_src[_pos])) _pos++; }
			private bool Match(char c) { if (_pos < _src.Length && _src[_pos] == c) { _pos++; return true; } return false; }
			private bool MatchStr(string s)
			{
				if (_pos + s.Length <= _src.Length && string.CompareOrdinal(_src, _pos, s, 0, s.Length) == 0)
				{
					_pos += s.Length;
					return true;
				}
				return false;
			}
			private void Expect(char c)
			{
				if (!Match(c))
					throw new ScriptedAttributeInitializerError($"Expected '{c}' at pos {_pos} in '{_owner.Name}'.");
			}
		}
	}
}
