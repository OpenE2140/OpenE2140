using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;
using OpenRA;
using OpenRA.FileSystem;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.UpdateRules;
using OpenRA.Traits;
using OpenE2140EncyclopediaInfo = OpenRA.Mods.OpenE2140.Traits.EncyclopediaInfo;

namespace OpenRA.Mods.OpenE2140.Utility;

using YamlFileSet = List<(IReadWritePackage Package, string File, List<MiniYamlNodeBuilder> Nodes)>;

internal sealed class CustomExtractYamlStringsCommand : IUtilityCommand
{
	string IUtilityCommand.Name { get { return "--extract-yaml-strings-adjacent"; } }

	bool IUtilityCommand.ValidateArguments(string[] args)
	{
		return args.Length <= 2;
	}

	[Desc("[FILENAME]", "Extract fluent strings that are not yet localized.")]
	void IUtilityCommand.Run(OpenRA.Utility utility, string[] args)
	{
		// HACK: The engine code assumes that Game.modData is set.
		var modData = Game.ModData = utility.ModData;

		var traitInfos = modData.ObjectCreator.GetTypes()
			.Where(t => t.Name.EndsWith("Info", StringComparison.InvariantCulture) && t.IsSubclassOf(typeof(TraitInfo)))
			.Select(t => new { TraitName = t.Name[..^4], TraitType = t })
			.GroupBy(a => a.TraitName)
			.Select(g =>
			{
				var trait = g.Select(a => a.TraitType).FirstOrDefault(t => t.Assembly != typeof(MobileInfo).Assembly)
					?? g.First().TraitType;

				return new { TraitName = g.Key, TraitType = trait };
			})
			.ToDictionary(
				t => t.TraitName,
				t => OpenRA.Utility.GetFields(t.TraitType).Where(OpenRA.Utility.HasAttribute<FluentReferenceAttribute>).Select(f => f.Name).ToArray())
			.Where(t => t.Value.Length > 0)
			.ToDictionary();

		// Extract from a specific map.
		if (args.Length == 2)
		{
			var mapPath = args[1];
			var resolved = Platform.ResolvePath(mapPath);

			using var package = (IReadWritePackage)modData.ModFiles.OpenPackage(resolved);
			ExtractFromMap(package, modData, traitInfos);

			return;
		}

		var modRules = new YamlFileSet();
		var seenFiles = new HashSet<(string PackageName, string File)>();

		foreach (var entry in UpdateUtils.LoadModYaml(modData, UpdateUtils.FilterExternalFiles(modData, modData.Manifest.Rules, [])))
			if (seenFiles.Add((entry.Package.Name, entry.File)))
				modRules.Add(entry);

		// Include files referenced in maps.
		foreach (var package in modData.MapCache.EnumerateMapPackagesWithoutCaching())
		{
			using var mapStream = package.GetStream("map.yaml");
			if (mapStream == null)
				continue;

			var yaml = new MiniYamlBuilder(null, MiniYaml.FromStream(mapStream, $"{package.Name}:map.yaml", false).ToList());
			var mapRulesNode = yaml.NodeWithKeyOrDefault("Rules");
			if (mapRulesNode != null)
				foreach (var entry in UpdateUtils.LoadExternalMapYaml(modData, mapRulesNode.Value, []))
					if (seenFiles.Add((entry.Package.Name, entry.File)))
						modRules.Add(entry);
		}

		var generatedFluentReferences = new HashSet<(string Yaml, string Ftl)>();
		foreach (var (package, file, nodes) in modRules)
		{
			var ftlFile = ExtractFromSourceFile(package, file, nodes, traitInfos);
			if (string.IsNullOrEmpty(ftlFile))
				continue;

			var fluentPath = Path.Combine(package.Name, ftlFile);
			if (File.Exists(fluentPath) && package == modData.Manifest.Package)
				generatedFluentReferences.Add((file, $"{modData.Manifest.Id}|{ftlFile}"));
		}

		modRules.Save();

		if (generatedFluentReferences.Count > 0)
			UpdateModYamlFluentMessages(modData, generatedFluentReferences);

		foreach (var package in modData.MapCache.EnumerateMapPackagesWithoutCaching())
			ExtractFromMap(package, modData, traitInfos);
	}

	private static string? ExtractFromSourceFile(
		IReadWritePackage package, string file, List<MiniYamlNodeBuilder> nodes,
		Dictionary<string, string[]> traitInfos)
	{
		var candidates = new List<ExtractionCandidate>();
		foreach (var actor in nodes)
			if (actor.Key != null)
				ExtractFromActor(actor, traitInfos, ref candidates);

		if (candidates.Count == 0)
			return null;

		string ftlFile;
		if (Regex.Match(file, "content/(?<faction>.*?)/((?<actor_type>.*?)/)?(?<actor_name>[^/]*)/rules.yaml") is Match { Success: true })
		{
			ftlFile = PathCombine([Path.GetDirectoryName(file)!, "strings.ftl"]);
		}
		else
		{
			ftlFile = Path.ChangeExtension(file, ".ftl");
		}

		var fluentPath = Path.Combine(package.Name, ftlFile);

		Directory.CreateDirectory(Path.GetDirectoryName(fluentPath)!);
		var startWithNewline = File.Exists(fluentPath);

		using (var fluentWriter = new StreamWriter(fluentPath, true) { NewLine = "\n" })
		{
			if (startWithNewline)
				fluentWriter.WriteLine();

			fluentWriter.WriteLine(BuildCandidateBlock(candidates));
		}

		return ftlFile;
	}

	private static string FormatFluentValue(string value)
	{
		return value.StartsWith("\n") ? value : $" {value}";
	}

	private static string BuildCandidateBlock(List<ExtractionCandidate> candidates)
	{
		var build = "";
		foreach (var grouping in candidates.GroupBy(t => t.Actor).OrderBy(g => g.Key))
		{
			if (grouping.Count() == 1)
			{
				var candidate = grouping.First();
				var key = $"{candidate.Actor}-{candidate.Key}";
				if (key == "actor-world-missiondata-briefing")
					key = "briefing";

				build += $"{key} ={FormatFluentValue(candidate.Value)}\n";
				foreach (var node in candidate.Nodes)
					node.Value.Value = key;
			}
			else
			{
				if (build.Length > 1 && build[..^2] != "\n\n")
					build += "\n";

				var key = grouping.Key;
				build += $"{key} =\n";
				foreach (var candidate in grouping.OrderBy(c => c.Key))
				{
					var type = candidate.Key;
					build += $"    .{type} ={FormatFluentValue(candidate.Value)}\n";

					foreach (var node in candidate.Nodes)
						node.Value.Value = $"{key}.{type}";
				}

				build += "\n";
			}
		}

		return build.Trim('\n');
	}

	private static void ExtractFromMap(IReadWritePackage package, ModData modData, Dictionary<string, string[]> traitInfos)
	{
		using var mapStream = package.GetStream("map.yaml");
		if (mapStream == null)
			return;

		var yaml = new MiniYamlBuilder(null, MiniYaml.FromStream(mapStream, $"{package.Name}:map.yaml", false).ToList());
		var mapRules = new YamlFileSet() { (package, "map.yaml", yaml.Nodes) };

		var mapRulesNode = yaml.NodeWithKeyOrDefault("Rules");
		if (mapRulesNode != null)
			mapRules.AddRange(UpdateUtils.LoadInternalMapYaml(modData, package, mapRulesNode.Value, []));

		const string Mapftl = "map.ftl";
		ExtractFromFile(Path.Combine(package.Name, Mapftl), mapRules, traitInfos, () =>
		{
			var node = yaml.NodeWithKeyOrDefault("FluentMessages");
			if (node != null)
			{
				var value = node.NodeValue<string[]>();
				if (!value.Contains(Mapftl))
					node.Value.Value = string.Join(", ", value.Concat([Mapftl]).ToArray());
			}
			else
			{
				yaml.Nodes.Add(new MiniYamlNodeBuilder("", ""));
				yaml.Nodes.Add(new MiniYamlNodeBuilder("FluentMessages", Mapftl));
			}
		});

		mapRules.Save();
	}

	private static void ExtractFromFile(string fluentPath, YamlFileSet yamlSet, Dictionary<string, string[]> traitInfos, Action? addAction = null)
	{
		var unsortedCandidates = new List<ExtractionCandidate>();
		var groupedCandidates = new Dictionary<HashSet<string>, List<ExtractionCandidate>>();

		// Get all string candidates.
		foreach (var (_, file, actors) in yamlSet)
		{
			var candidates = new List<ExtractionCandidate>();
			foreach (var actor in actors)
				if (actor.Key != null)
					ExtractFromActor(actor, traitInfos, ref candidates);

			if (candidates.Count > 0)
			{
				var ruleFilename = file.Split('/').Last();
				groupedCandidates[[ruleFilename]] = [];
				for (var i = 0; i < candidates.Count; i++)
				{
					var candidate = candidates[i];
					candidate.Filename = ruleFilename;
					unsortedCandidates.Add(candidate);
				}
			}
		}

		if (unsortedCandidates.Count == 0)
			return;

		// Join matching candidates.
		foreach (var candidate in unsortedCandidates)
		{
			HashSet<string>? foundHash = null;
			ExtractionCandidate? found = default;
			foreach (var (hash, candidates) in groupedCandidates)
			{
				foreach (var c in candidates)
				{
					if (c.Actor == candidate.Actor && c.Key == candidate.Key && c.Value == candidate.Value)
					{
						foundHash = hash;
						found = c;
						break;
					}
				}

				if (foundHash != null)
					break;
			}

			if (foundHash == null || found == null)
			{
				var hash = groupedCandidates.Keys.First(t => t.First() == candidate.Filename);
				groupedCandidates[hash].Add(candidate);
				continue;
			}

			var newHash = foundHash.Append(candidate.Filename).OfType<string>().ToHashSet();
			candidate.Nodes.AddRange(found.Value.Nodes);
			groupedCandidates[foundHash].Remove(found.Value);

			var nHash = groupedCandidates.FirstOrDefault(t => t.Key.SetEquals(newHash));
			if (nHash.Key != null)
				groupedCandidates[nHash.Key].Add(candidate);
			else
				groupedCandidates[newHash] = [candidate];
		}

		addAction?.Invoke();

		// StreamWriter can't create new directories.
		var startWithNewline = File.Exists(fluentPath);
		if (!startWithNewline)
			Directory.CreateDirectory(Path.GetDirectoryName(fluentPath)!);

		// Write output .ftl files.
		using (var fluentWriter = new StreamWriter(fluentPath, true) { NewLine = "\n" })
		{
			foreach (var (filename, candidates) in groupedCandidates.OrderBy(t => string.Join(',', t.Key)))
			{
				if (candidates.Count == 0)
					continue;

				if (startWithNewline)
					fluentWriter.WriteLine();
				else
					startWithNewline = true;

					// Pushing blocks to string first allows for fancier formatting.
					var build = "";
					foreach (var grouping in candidates.GroupBy(t => t.Actor))
					{
						if (grouping.Count() == 1)
						{
							var candidate = grouping.First();
							var key = $"{candidate.Actor}-{candidate.Key}";
							if (key == "actor-world-missiondata-briefing")
								key = "briefing";

							build += $"{key} ={FormatFluentValue(candidate.Value)}\n";
							foreach (var node in candidate.Nodes)
								node.Value.Value = key;
						}
						else
						{
							if (build.Length > 1 && build[..^2] != "\n\n")
								build += "\n";

							var key = grouping.Key;
							build += $"{key} =\n";
							foreach (var candidate in grouping)
							{
								var type = candidate.Key;
								build += $"    .{type} ={FormatFluentValue(candidate.Value)}\n";

								foreach (var node in candidate.Nodes)
									node.Value.Value = $"{key}.{type}";
							}

							build += "\n";
						}
					}

				fluentWriter.WriteLine(build.Trim('\n'));
			}

			//fluentWriter.WriteLine();
		}
	}

	private static void UpdateModYamlFluentMessages(ModData modData, HashSet<(string Yaml, string Ftl)> fluentReferences)
	{
		if (modData.Manifest.Package is not IReadWritePackage modPackage)
			return;

		var rootModYamlNodes = MiniYaml
			.FromStream(modPackage.GetStream("mod.yaml"), $"{modPackage.Name}:mod.yaml", false)
			.Select(n => new MiniYamlNodeBuilder(n))
			.ToList();

		var includeFiles = rootModYamlNodes
			.Where(n => n.Key == "Include")
			.Select(n => n.Value.Value)
			.ToList();

		var rulesYamlToModYaml = new Dictionary<string, string>();
		foreach (var includeFile in includeFiles)
		{
			using var stream = modPackage.GetStream(includeFile);
			if (stream == null)
				continue;

			var nodes = MiniYaml
				.FromStream(stream, $"{modPackage.Name}:{includeFile}", false)
				.Select(n => new MiniYamlNodeBuilder(n))
				.ToList();

			var rulesNode = nodes.FirstOrDefault(n => n.Key == "Rules");
			if (rulesNode?.Value?.Nodes == null)
				continue;

			foreach (var ruleNode in rulesNode.Value.Nodes)
			{
				if (ruleNode.Key == null)
					continue;

				var path = ruleNode.Key.Contains('|') ? ruleNode.Key.Split('|')[1] : ruleNode.Key;
				rulesYamlToModYaml[path] = includeFile;
			}
		}

		var referencesByModYaml = new Dictionary<string, HashSet<(string Yaml, string FtlRef)>>();
		foreach (var (yaml, ftl) in fluentReferences)
		{
			var path = yaml.Contains('|') ? yaml.Split('|')[1] : yaml;
			if (!rulesYamlToModYaml.TryGetValue(path, out var modYamlFile))
				modYamlFile = "mod.yaml";

			if (!referencesByModYaml.TryGetValue(modYamlFile, out var set))
			{
				set = [];
				referencesByModYaml[modYamlFile] = set;
			}

			set.Add((modYamlFile, ftl));
		}

		foreach (var (modYamlFile, references) in referencesByModYaml)
		{
			using var stream = modPackage.GetStream(modYamlFile);
			if (stream == null)
				continue;

			var text = stream.ReadAllText();
			var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();

			var existingEntries = new HashSet<string>();
			var inFluentMessages = false;
			var fluentHeaderIndex = -1;
			var lastFluentEntryIndex = -1;
			for (var i = 0; i < lines.Count; i++)
			{
				var line = lines[i];
				if (line.TrimStart().StartsWith("FluentMessages:", StringComparison.Ordinal))
				{
					inFluentMessages = true;
					fluentHeaderIndex = i;
					lastFluentEntryIndex = i;
					continue;
				}

				if (!inFluentMessages)
					continue;

				if (line.Length > 0 && !char.IsWhiteSpace(line[0]))
					break;

				if (!string.IsNullOrWhiteSpace(line))
				{
					lastFluentEntryIndex = i;
					var trimmed = line.Trim();
					if (!string.IsNullOrEmpty(trimmed))
						existingEntries.Add(trimmed.TrimEnd(':'));
				}
			}

			var newReferences = references
				.Where(r => !existingEntries.Contains(r.FtlRef))
				.OrderBy(r => r)
				.ToList();

			if (newReferences.Count == 0)
				continue;

			if (fluentHeaderIndex == -1)
			{
				if (lines.Count > 0 && !string.IsNullOrWhiteSpace(lines[^1]))
					lines.Add("");

				lines.Add("FluentMessages:");
				foreach (var reference in newReferences)
					lines.Add($"\t{reference.FtlRef}");

				lines.Add("");
			}
			else
			{
				var insertIndex = lastFluentEntryIndex + 1;
				var newLines = newReferences.Select(reference => $"\t{reference.FtlRef}").ToList();
				lines.InsertRange(insertIndex, newLines);
			}

			modPackage.Update(modYamlFile, Encoding.UTF8.GetBytes(string.Join("\n", lines)));
		}
	}

	private struct ExtractionCandidate(string actor, string key, string value, MiniYamlNodeBuilder node)
	{
		public string? Filename;
		public readonly string Actor = actor;
		public readonly string Key = key;
		public readonly string Value = value;
		public readonly List<MiniYamlNodeBuilder> Nodes = [node];
	}

	private static string ToLowerActor(string actor)
	{
		var s = actor.Replace('.', '-').Replace('_', '-').ToLowerInvariant();
		if (actor[0] == '^')
			return $"meta-{s[1..]}";
		else
			return $"actor-{s}";
	}

	private static string PathCombine(IEnumerable<string> paths)
	{
		return paths.Select(s => s.Replace("\\", "/")).JoinWith("/");
	}

	private static string ToLower(string value)
	{
		if (string.IsNullOrEmpty(value))
			return "";

		var s = new StringBuilder();
		for (var i = 0; i < value.Length; i++)
		{
			var c = value[i];
			if (char.IsUpper(c))
			{
				if (i > 0)
					s.Append('-');

				s.Append(char.ToLowerInvariant(c));
			}
			else
				s.Append(c);
		}

		return s.ToString();
	}

	private static readonly Dictionary<string, string> EncyclopediaCategoryKeys = new()
	{
		["ED - Aircraft"] = "actor-encyclopedia-category-ed-aircraft",
		["ED - Buildings"] = "actor-encyclopedia-category-ed-buildings",
		["ED - Infantry"] = "actor-encyclopedia-category-ed-infantry",
		["ED - Ships"] = "actor-encyclopedia-category-ed-ships",
		["ED - Vehicles"] = "actor-encyclopedia-category-ed-vehicles",
		["UCS - Aircraft"] = "actor-encyclopedia-category-ucs-aircraft",
		["UCS - Buildings"] = "actor-encyclopedia-category-ucs-buildings",
		["UCS - Infantry"] = "actor-encyclopedia-category-ucs-infantry",
		["UCS - Ships"] = "actor-encyclopedia-category-ucs-ships",
		["UCS - Vehicles"] = "actor-encyclopedia-category-ucs-vehicles",
		["Shared - Aircraft"] = "actor-encyclopedia-category-shared-aircraft",
		["Shared - Buildings"] = "actor-encyclopedia-category-shared-buildings",
	};

	private static readonly Dictionary<string, string> EncyclopediaArmorKeys = new()
	{
		["Heavy"] = "actor-encyclopedia-armor-heavy",
		["Medium"] = "actor-encyclopedia-armor-medium",
		["Light"] = "actor-encyclopedia-armor-light",
	};

	private static readonly Dictionary<string, string> EncyclopediaResistanceKeys = new()
	{
		["High"] = "actor-encyclopedia-resistance-high",
		["Medium"] = "actor-encyclopedia-resistance-medium",
	};

	private static readonly Dictionary<string, string> EncyclopediaArmamentKeys = new()
	{
		["None"] = "actor-encyclopedia-armament-none",
	};

	private static string GetMessageKey(string actorName, string candidateKey)
	{
		var key = $"{actorName}-{candidateKey}";
		if (key == "actor-world-missiondata-briefing")
			key = "briefing";

		return key;
	}

	private static void ExtractFromActor(MiniYamlNodeBuilder actor, Dictionary<string, string[]> traitInfos, ref List<ExtractionCandidate> candidates)
	{
		if (actor.Value?.Nodes == null)
			return;

		foreach (var trait in actor.Value.Nodes)
		{
			if (trait.Key == null)
				continue;

			var traitSplit = trait.Key.Split('@');
			var traitInfo = traitSplit[0];
			if (!traitInfos.TryGetValue(traitInfo, out var type) || trait.Value?.Nodes == null)
				continue;

			foreach (var property in trait.Value.Nodes)
			{
				if (property.Key == null)
					continue;

				var propertyType = property.Key.Split('@')[0];
				if (!type.Contains(propertyType))
					continue;

				var propertyValue = property.Value.Value;
				if (string.IsNullOrEmpty(propertyValue) || UpdateUtils.IsAlreadyExtracted(propertyValue) || !propertyValue.Any(char.IsLetterOrDigit))
					continue;

				var actorName = ToLowerActor(actor.Key);

				// Reuse existing core Encyclopedia keys (category, armor, resistance, armament)
				// when the YAML value matches one of the shared strings.
				if (traitInfo == nameof(Encyclopedia))
				{
					var sharedKey = propertyType switch
					{
						nameof(OpenE2140EncyclopediaInfo.Category) when EncyclopediaCategoryKeys.TryGetValue(propertyValue.Trim(), out var k) => k,
						nameof(OpenE2140EncyclopediaInfo.Armor) when EncyclopediaArmorKeys.TryGetValue(propertyValue.Trim(), out var k) => k,
						nameof(OpenE2140EncyclopediaInfo.Resistance) when EncyclopediaResistanceKeys.TryGetValue(propertyValue.Trim(), out var k) => k,
						nameof(OpenE2140EncyclopediaInfo.Armament) when EncyclopediaArmamentKeys.TryGetValue(propertyValue.Trim(), out var k) => k,
						_ => null
					};

					if (sharedKey != null)
					{
						property.Value.Value = sharedKey;
						continue;
					}
				}

				var replaced = false;
				var value = propertyValue;
				if (value.Contains("\\n"))
				{
					value = value.Replace("\\n", "\n    ");
					replaced = true;
				}

				// Preserve indentation
				value = (replaced ? "\n    " : "") + value.Trim().Trim('\n');

				ExtractionCandidate candidate;
				var key = traitInfo;
				if (traitInfo == nameof(Buildable))
				{
					candidate = new ExtractionCandidate(actorName, ToLower(propertyType), value, property);
				}
				else if (traitInfo == nameof(Encyclopedia))
				{
					candidate = new ExtractionCandidate($"{actorName}-encyclopedia", ToLower(propertyType), value, property);
				}
				else if (traitInfo == nameof(Tooltip) || traitInfo == nameof(EditorOnlyTooltipInfo)[..^4])
				{
					if (traitSplit.Length > 1)
						key = $"{traitSplit[1].ToLowerInvariant()}-{propertyType}";
					else
						key = propertyType;

					candidate = new ExtractionCandidate(actorName, ToLower(key), value, property);
				}
				else
				{
					if (traitSplit.Length > 1)
						key += $"-{traitSplit[1]}";

					key += $"-{ToLower(propertyType)}";

					candidate = new ExtractionCandidate(actorName, key.ToLowerInvariant(), value, property);
				}

				// Some generated keys (e.g. the remapped "briefing" key) do not contain
				// a hyphen, so IsAlreadyExtracted does not catch them. Skip when the YAML
				// value is already the key we would generate.
				if (propertyValue.Trim() == GetMessageKey(candidate.Actor, candidate.Key))
					continue;

				candidates.Add(candidate);
			}
		}
	}
}
