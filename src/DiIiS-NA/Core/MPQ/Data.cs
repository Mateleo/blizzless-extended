using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.Core.Types.SNO;
using Gibbed.IO;
using Microsoft.Data.Sqlite;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using Spectre.Console;

namespace DiIiS_NA.Core.MPQ
{
    [AttributeUsage(AttributeTargets.All, AllowMultiple = false)]
    public class SnoFileNameAttribute : Attribute 
    {
        public string FileName { get; }

        public SnoFileNameAttribute(string fileName)
        {
            FileName = fileName;
        }
    }
    public class Data
    {
        private readonly CascStorage _casc;
        // SNO id and name of every asset in the installed game's CoreTOC.dat, by group (CASC only).
        private readonly Dictionary<SNOGroup, List<(int SnoId, string Name)>> _toc;

        public bool Loaded { get; }
        public string Source { get; }

        public Dictionary<SNOGroup, ConcurrentDictionary<int, Asset>> Assets = new Dictionary<SNOGroup, ConcurrentDictionary<int, Asset>>();
        public readonly Dictionary<SNOGroup, Type> Parsers = new Dictionary<SNOGroup, Type>();
        private readonly Dictionary<SNOGroup, Func<IAssetFile, FileFormat>> _parserFactories = new Dictionary<SNOGroup, Func<IAssetFile, FileFormat>>();
        #region Словари
        public static Dictionary<string, int> DictSNOAccolade = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOAct = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOActor = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOAdventure = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOAmbientSound = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOAnim = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOAnimation2D = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOAnimSet = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOBossEncounter = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOCondition = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOConversation = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOEffectGroup = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOEncounter = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOGameBalance = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOMarkerSet = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOMonster = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOMusic = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOObserver = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOLore = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOLevelArea = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOPower = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOPhysMesh = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNORopes = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOQuest = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOQuestRange = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNORecipe = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOScene = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOSkillKit = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOTutorial = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOWeathers = new Dictionary<string, int>();
        public static Dictionary<string, int> DictSNOWorlds = new Dictionary<string, int>();
        #endregion


        private static readonly Logger Logger = LogManager.CreateLogger("MPQWorker");

        /// <summary>Game data from an installed game's CASC storage.</summary>
        public Data(CascStorage casc)
        {
            _casc = casc;
            _toc = new Dictionary<SNOGroup, List<(int, string)>>();
            foreach (var (group, snoId, name) in casc.ReadCoreToc())
            {
                if (!_toc.TryGetValue((SNOGroup)group, out var entries))
                    _toc[(SNOGroup)group] = entries = new List<(int, string)>();
                entries.Add((snoId, name));
            }
            Loaded = true;
            Source = $"{casc.GameDirectory} ({casc.FileCount} files)";
            GameDataFormat.IsInstalledGame = true;
        }

        public void Init()
        {
            Logger.Info("Loading Diablo III Assets...");

            this.InitCatalog();
            this.LoadCatalogs();
        }

        private void InitCatalog()
        {
            foreach (SNOGroup group in Enum.GetValues(typeof(SNOGroup)))
            {
                this.Assets.Add(group, new ConcurrentDictionary<int, Asset>());
            }

            foreach (var type in Assembly.GetExecutingAssembly().GetTypes())
            {
                if (!type.IsSubclassOf(typeof(FileFormat))) continue;
                var attributes = (FileFormatAttribute[])type.GetCustomAttributes(typeof(FileFormatAttribute), false);
                if (attributes.Length == 0) continue;

                Parsers.Add(attributes[0].Group, type);
                var ctor = type.GetConstructor(new[] { typeof(IAssetFile) });
                if (ctor != null)
                {
                    var param = Expression.Parameter(typeof(IAssetFile), "file");
                    var factory = Expression.Lambda<Func<IAssetFile, FileFormat>>(
                        Expression.Convert(Expression.New(ctor, param), typeof(FileFormat)), param).Compile();
                    _parserFactories.Add(attributes[0].Group, factory);
                }
            }
        }

        private void LoadCatalogs()
        {
            this.LoadSNODict(DictSNOAccolade, SNOGroup.Accolade);
            this.LoadSNODict(DictSNOAct, SNOGroup.Act);
            this.LoadSNODict(DictSNOActor, SNOGroup.Actor);
            this.LoadSNODict(DictSNOAdventure, SNOGroup.Adventure);
            this.LoadSNODict(DictSNOAmbientSound, SNOGroup.AmbientSound);
            this.LoadSNODict(DictSNOAnim, SNOGroup.Anim);
            this.LoadSNODict(DictSNOAnimation2D, SNOGroup.Animation2D);
            this.LoadSNODict(DictSNOAnimSet, SNOGroup.AnimSet);
            this.LoadSNODict(DictSNOBossEncounter, SNOGroup.BossEncounter);
            this.LoadSNODict(DictSNOConversation, SNOGroup.Conversation);
            this.LoadSNODict(DictSNOEffectGroup, SNOGroup.EffectGroup);
            this.LoadSNODict(DictSNOEncounter, SNOGroup.Encounter);
            this.LoadSNODict(DictSNOGameBalance, SNOGroup.GameBalance);
            this.LoadSNODict(DictSNOLevelArea, SNOGroup.LevelArea);
            this.LoadSNODict(DictSNOLore, SNOGroup.Lore);
            this.LoadSNODict(DictSNOMarkerSet, SNOGroup.MarkerSet);
            this.LoadSNODict(DictSNOMonster, SNOGroup.Monster);
            this.LoadSNODict(DictSNOMusic, SNOGroup.Music);
            this.LoadSNODict(DictSNOObserver, SNOGroup.Observer);
            this.LoadSNODict(DictSNOPhysMesh, SNOGroup.PhysMesh);
            this.LoadSNODict(DictSNOPower, SNOGroup.Power);
            this.LoadSNODict(DictSNOQuest, SNOGroup.Quest);
            this.LoadSNODict(DictSNOQuestRange, SNOGroup.QuestRange);
            this.LoadSNODict(DictSNORecipe, SNOGroup.Recipe);
            this.LoadSNODict(DictSNORopes, SNOGroup.Rope);
            this.LoadSNODict(DictSNOScene, SNOGroup.Scene);
            this.LoadSNODict(DictSNOSkillKit, SNOGroup.SkillKit);
            this.LoadSNODict(DictSNOTutorial, SNOGroup.Tutorial);
            this.LoadSNODict(DictSNOWeathers, SNOGroup.Weather);
            this.LoadSNODict(DictSNOWorlds, SNOGroup.Worlds);
            this.LoadDBCatalog();
            // Free startup-only indexes now that every Asset knows its group, id, name and CASC size.
            _toc.Clear();
            _casc.ReleaseFileIndex();
            #if DEBUG
            SnoBreakdown();
            #endif
        }

        public void SnoBreakdown(bool fullBreakdown = false)
        {
            Console.WriteLine();
            if (Program.IsTargetEnabled("ansi"))
                Console.Clear();
            var breakdownChart = new BreakdownChart()
                .FullSize()
                .AddItem("Actor", DictSNOActor.Count, Color.Blue)
                .AddItem("Effect Group", DictSNOEffectGroup.Count, Color.Yellow)
                .AddItem("Game Balance", DictSNOGameBalance.Count, Color.Cyan3)
                .AddItem("Monster", DictSNOMonster.Count, Color.Red)
                .AddItem("Power", DictSNOPower.Count, Color.LightPink1)
                .AddItem("Quest", DictSNOQuest.Count, Color.Fuchsia)
                .AddItem("Quest Range", DictSNOQuestRange.Count, Color.Magenta2_1)
                .AddItem("Recipe", DictSNORecipe.Count, Color.Lime)
                .AddItem("Scene", DictSNOScene.Count, Color.DarkOrange3);

            if (fullBreakdown)
            {
                breakdownChart.AddItem("Accolade", DictSNOAccolade.Count, Color.Gold1)
                    .AddItem("Boss Encounter", DictSNOBossEncounter.Count, Color.Cornsilk1)
                    .AddItem("Act", DictSNOAct.Count, Color.IndianRed)
                    .AddItem("Adventure", DictSNOAdventure.Count, Color.Orange4_1)
                    .AddItem("Ambient Sound", DictSNOAmbientSound.Count, Color.OrangeRed1)
                    .AddItem("Animations", DictSNOAnim.Count, Color.Orchid)
                    .AddItem("Animation 2D", DictSNOAnimation2D.Count, Color.BlueViolet)
                    .AddItem("Animation Set", DictSNOAnimSet.Count, Color.LightGoldenrod1)
                    .AddItem("Conversation", DictSNOConversation.Count, Color.Aquamarine1_1)
                    .AddItem("Encounter", DictSNOEncounter.Count, Color.Green3_1)
                    .AddItem("Level Area", DictSNOLevelArea.Count, Color.Grey62)
                    .AddItem("Lore", DictSNOLore.Count, Color.Plum4)
                    .AddItem("Marker Set", DictSNOMarkerSet.Count, Color.Salmon1)
                    .AddItem("Music", DictSNOMusic.Count, Color.Olive)
                    .AddItem("Observer", DictSNOObserver.Count, Color.Violet)
                    .AddItem("Phys Mesh", DictSNOPhysMesh.Count, Color.CornflowerBlue)
                    .AddItem("Ropes", DictSNORopes.Count, Color.Yellow2)
                    .AddItem("Skill Kit", DictSNOSkillKit.Count, Color.DeepPink4_1)
                    .AddItem("Tutorial", DictSNOTutorial.Count, Color.NavajoWhite3)
                    .AddItem("Weather", DictSNOWeathers.Count, Color.Navy)
                    .AddItem("Worlds", DictSNOWorlds.Count, Color.SlateBlue3_1);
            }

            AnsiConsole.Write(breakdownChart);
            Console.WriteLine();
        }
        private void LoadSNODict(Dictionary<string, int> DictSNO, SNOGroup group)
        {
            // The installed game's table of contents lists every asset and its id.
            DictSNO.Clear();
            if (_toc.TryGetValue(group, out var entries))
            {
                DictSNO.EnsureCapacity(entries.Count);
                foreach (var (snoId, name) in entries)
                    DictSNO[name] = snoId;
            }

            string prefix = $"Base\\{group}\\";
            string ext = FileExtensions.Extensions[(int)group];
            var assets = this.Assets[group];
            this.Parsers.TryGetValue(group, out var parser);
            this._parserFactories.TryGetValue(group, out var factory);

            foreach (var point in DictSNO)
            {
                if (_casc.TryGetFileSize(string.Concat(prefix, point.Key, ext), out var size))
                {
                    var asset = new MPQAsset(group, point.Value, point.Key);
                    asset.SetCascFile(_casc, size);
                    assets.TryAdd(asset.SNOId, asset);
                    if (parser != null)
                    {
                        asset.Parser = parser;
                        asset.ParserFactory = factory;
                    }
                }
            }
            //Logger.Info("Loaded assets - {0}, Category - {1}", Assets[group].Count, group);

        }

        private void LoadDBCatalog()
        {
            int assetCount = 0;
            var timerStart = DateTime.Now;

            using (var cmd = new SqliteCommand("SELECT * FROM TOC", Storage.DBManager.MPQMirror))
            {
                var itemReader = cmd.ExecuteReader();

                if (itemReader.HasRows)
                {
                    while (itemReader.Read())
                    {
                        ProcessAsset(new DBAsset(
                            (SNOGroup)Enum.Parse(typeof(SNOGroup), itemReader["SNOGroup"].ToString()),
                            Convert.ToInt32(itemReader["SNOId"]),
                            itemReader["Name"].ToString()));
                        assetCount++;
                    }
                }
            }


        }

        /// <summary>
        /// Adds the asset to the dictionary and tries to parse it if a parser
        /// is found and lazy loading is deactivated
        /// </summary>
        /// <param name="asset">New asset to be processed</param>
        private void ProcessAsset(Asset asset)
        {
            this.Assets[asset.Group].TryAdd(asset.SNOId, asset);
            if (!this.Parsers.TryGetValue(asset.Group, out var parser)) return;

            asset.Parser = parser;
            if (this._parserFactories.TryGetValue(asset.Group, out var factory))
                asset.ParserFactory = factory;
        }

        private IAssetFile GetFile(string fileName) => _casc.GetFile(@"Base\" + fileName);

        /// <summary>The contents of a file of the installed game by its full name, e.g. enUS\StringList\X.stl; null when it has none.</summary>
        public byte[] ReadFile(string name) => _casc.TryGetFileSize(name, out _) ? _casc.ReadAllBytes(name) : null;
    }
}
