using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Text.Json;
using StockGame;

static class Program
{
    static object ToTree(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(p=>p.Name,p=>ToTree(p.Value)),
        JsonValueKind.Array => value.EnumerateArray().Select(ToTree).ToList(),
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };
    static object Read(string path)
    {
        using var doc=JsonDocument.Parse(File.ReadAllText(path));
        return ToTree(doc.RootElement);
    }
    static object Coerce(object raw, Type type)
    {
        if (raw == null) return type.IsValueType ? Activator.CreateInstance(type) : null;
        if (type != typeof(GameConfig) && typeof(UnityEngine.Object).IsAssignableFrom(type)) return null;
        if (type == typeof(string)) return Convert.ToString(raw,System.Globalization.CultureInfo.InvariantCulture);
        if (type.IsEnum) return Enum.ToObject(type,Convert.ToInt32(raw));
        if (type.IsPrimitive) return Convert.ChangeType(raw,type,System.Globalization.CultureInfo.InvariantCulture);
        var value = Activator.CreateInstance(type);
        if (value is IList list && raw is IList input)
        {
            foreach (var item in input) list.Add(Coerce(item,type.GetGenericArguments()[0]));
        }
        else if (raw is Dictionary<string,object> fields)
        {
            foreach (var field in type.GetFields(BindingFlags.Instance|BindingFlags.Public))
                if (fields.TryGetValue(field.Name,out var fieldValue)) field.SetValue(value,Coerce(fieldValue,field.FieldType));
        }
        return value;
    }
    static void Write(string path, object value) => File.WriteAllText(path,MiniJson.Serialize(JsonMapper.ToTree(value),false));
    static void Main(string[] args)
    {
        var root = Path.GetFullPath(args[0]);
        var unity = Directory.GetParent(root).FullName;
        var outputs = Path.Combine(root,"tests","results","unity_reference");
        Directory.CreateDirectory(outputs);
        UnityEngine.Application.dataPath=Path.Combine(unity,"Assets");
        var config = (GameConfig)Coerce(Read(Path.Combine(root,"data","game_config.json")),typeof(GameConfig));
        config.balance.run.fixedSeed = 12345;
        UnityEngine.Resources.Config = config;
        Cfg.Store = new ConfigStore();
        foreach (var pair in config.Trees()) Cfg.Store.Inject(pair.Key,pair.Value);
        foreach (var pair in new Dictionary<string,string>{{"companies","companies"},{"events","events"},{"news","news"},{"posts","community_posts"},{"comments","community_comments"},{"story","story_milestones"}})
            Cfg.Store.Inject(pair.Key,Read(Path.Combine(unity,"data",pair.Value+".json")));
        Game.SaveDirOverride=Path.Combine(outputs,"saves");
        var game = Game.I = new Game();
        game.NewGame();
        game.TodayJobs();
        Write(Path.Combine(outputs,"start.json"),game.S);
        game.CompleteJob(60000,"store",true);
        game.EnsureTradingStarted();
        game.Buy(game.S.Tradable[0],10);
        game.AdvanceTicks(30);
        game.Sell(game.S.Tradable[0],5);
        game.UseRecoveryItem("meal");
        Write(Path.Combine(outputs,"midday.json"),game.S);
        game.AdvanceTicks(150);
        game.FinalizeSettlement();
        game.PrepareNight();
        game.Sleep();
        var future=game.JobsOn(3)[0];
        game.PlanJob(3,future);
        for (int day=2;day<=7;day++)
        {
            var job=game.TodayJobs()[0];
            game.CompleteJob(game.JobBasePay(job),job,true);
            game.AdvanceTicks(180);
            game.FinalizeSettlement();
            game.Sleep();
        }
        game.TodayJobs();
        Write(Path.Combine(outputs,"week2.json"),game.S);
        Console.WriteLine("Unity C# reference snapshots generated (seed 12345).");
    }
}
