using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace AzurLaneL2D
{
    internal sealed class WikiTags
    {
        internal const string Caption = "角色属性（碧蓝WIKI）";
        internal static readonly string[] Keys = { "发色","瞳色","萌点","性格","身份","关键词","持有物","特性标签" };
        public sealed class Field { public string raw { get; set; } public string[] tags { get; set; } }
        public sealed class Role
        {
            public string name { get; set; }
            public string alias { get; set; }
            public Dictionary<string,Field> fields { get; set; }
        }
        public sealed class Data
        {
            public int schema { get; set; }
            public string source { get; set; }
            public Dictionary<string,Role> characters { get; set; }
            public Dictionary<string,string> assets { get; set; }
            public Dictionary<string,string[]> finder_names { get; set; }
        }
        readonly Dictionary<string,string[]> finderNames = new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,Role> byAsset = new Dictionary<string,Role>(StringComparer.OrdinalIgnoreCase);
        internal bool Available { get { return byTag.Count>0; } }
        readonly Dictionary<string,HashSet<Role>> byTag = new Dictionary<string,HashSet<Role>>(StringComparer.Ordinal);
        // Only validated display values from the seven searchable fields, one entry per role.
        readonly Dictionary<Role,List<string>> finderText = new Dictionary<Role,List<string>>();
        string[] spacedTags = new string[0];
        internal static WikiTags Load(string path)
        {
            var index = new WikiTags();
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length > 16000000) return index;
                var data = new JavaScriptSerializer { MaxJsonLength=16000000 }.Deserialize<Data>(File.ReadAllText(path));
                if(data.schema!=1 || data.source!="碧蓝航线WIKI (wiki.biligame.com/blhx)") return index;
                foreach(var group in data.assets.GroupBy(p=>p.Key,StringComparer.OrdinalIgnoreCase))
                {
                    var names=group.Select(p=>p.Value).Distinct(StringComparer.Ordinal).ToArray();
                    Role role;
                    if(names.Length==1 && data.characters.TryGetValue(names[0],out role) && role.fields!=null)
                        index.byAsset.Add(group.Key,role);
                }
                if(data.finder_names!=null)
                    foreach(var entry in data.finder_names)
                        if(index.byAsset.ContainsKey(entry.Key) && entry.Value!=null && entry.Value.Length>0 &&
                           entry.Value.All(s=>!string.IsNullOrWhiteSpace(s)))
                            index.finderNames[entry.Key]=entry.Value;
                foreach(var role in index.byAsset.Values.Distinct())
                {
                    foreach(var key in Keys)
                    {
                        Field field;
                        if(!role.fields.TryGetValue(key,out field)) continue;
                        if(field==null || string.IsNullOrWhiteSpace(field.raw) || field.tags==null)
                        { role.fields.Remove(key); continue; }
                        var parts=key=="萌点" || key=="特性标签" ? field.raw.Split('、') : new[]{field.raw};
                        var expected=parts.Select(s=>s.Trim()).Where(s=>s.Length>0).Distinct(StringComparer.Ordinal);
                        if(!field.tags.SequenceEqual(expected,StringComparer.Ordinal)) role.fields.Remove(key);
                    }
                }
                foreach(var key in Keys.Take(7))
                {
                    foreach(var role in index.byAsset.Values.Distinct())
                    {
                        Field field;
                        if(!role.fields.TryGetValue(key,out field)) continue;
                        List<string> text;
                        if(!index.finderText.TryGetValue(role,out text))
                            index.finderText.Add(role,text=new List<string>());
                        text.Add(field.raw);
                        foreach(string value in field.tags)
                        {
                            HashSet<Role> roles;
                            if(!index.byTag.TryGetValue(value,out roles))
                                index.byTag.Add(value,roles=new HashSet<Role>());
                            roles.Add(role);
                        }
                    }
                }
                index.spacedTags = index.byTag.Keys.Where(t=>t.Any(char.IsWhiteSpace))
                    .OrderByDescending(t=>t.Length).ToArray();
            }
            catch(Exception) { return new WikiTags(); }
            return index;
        }

        internal static WikiTags LoadDefault()
        {
            return Load(Path.Combine(AppPaths.BaseDir,"data","wiki-tags.json"));
        }

        // Preserve spaces within an exact Wiki value, including in mixed queries.
        internal IEnumerable<string> FinderTerms(string text)
        {
            int pos=0;
            while(pos<text.Length)
            {
                if(char.IsWhiteSpace(text[pos])) { pos++; continue; }
                int start=pos;
                if(text[pos]=='#') pos++;
                foreach(string tag in spacedTags)
                {
                    int end=pos+tag.Length;
                    if(end>text.Length || (end<text.Length && !char.IsWhiteSpace(text[end]))) continue;
                    if(string.CompareOrdinal(text,pos,tag,0,tag.Length)!=0) continue;
                    pos=end;
                    break;
                }
                while(pos<text.Length && !char.IsWhiteSpace(text[pos])) pos++;
                yield return text.Substring(start,pos-start);
            }
        }

        internal HashSet<Role> FindTag(string value)
        {
            if(string.IsNullOrWhiteSpace(value)) return null;
            if(value.StartsWith("#",StringComparison.Ordinal))
            {
                HashSet<Role> exact;
                return byTag.TryGetValue(value.Substring(1),out exact) ? exact : null;
            }

            // Match once per query term, independently of the number of skins and variants.
            var roles=new HashSet<Role>();
            foreach(var entry in finderText)
            {
                foreach(string field in entry.Value)
                {
                    if(field.IndexOf(value,StringComparison.Ordinal)<0) continue;
                    roles.Add(entry.Key);
                    break;
                }
                // Keep literal 黑子 (e.g. a Go stone) alongside the requested hair-colour reading.
                Field hair;
                if(value=="黑子" && entry.Key.fields.TryGetValue("发色",out hair) && hair.raw=="黑紫")
                    roles.Add(entry.Key);
            }
            return roles.Count>0 ? roles : null;
        }

        // Keep ship names and skin titles separate from the seven original Wiki fields.
        string[] FinderNames(string key)
        {
            string[] labels;
            if(!finderNames.TryGetValue(key,out labels))
                finderNames.TryGetValue(SkinChoice.BaseKey(key),out labels);
            return labels;
        }

        internal bool MatchesName(SkinChoice choice,Role role,string term)
        {
            if(role==null) return false;
            if((role.name ?? "").IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0 ||
               (role.alias ?? "").IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0) return true;
            foreach(var key in new[]{choice.Key,choice.OtherForm})
            {
                if(string.IsNullOrEmpty(key)) continue;
                foreach(var part in key.Split(new[]{" / "},StringSplitOptions.None))
                {
                    var labels=FinderNames(part);
                    if(labels!=null && labels.Any(s=>s.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0))
                        return true;
                }
            }
            return false;
        }

        internal void FillFinderName(SkinChoice choice)
        {
            var role=FinderRole(choice);
            if(role==null || string.IsNullOrWhiteSpace(role.name)) return;
            var labels=FinderNames(choice.Key);
            if(string.IsNullOrWhiteSpace(choice.Display) || (labels!=null &&
                (choice.Display.EndsWith("（近似）",StringComparison.Ordinal) ||
                 (choice.Display.IndexOf(labels[0],StringComparison.OrdinalIgnoreCase)<0 &&
                  choice.Display.IndexOf(role.name,StringComparison.OrdinalIgnoreCase)<0))))
                choice.Display=role.name + (labels!=null && labels.Length>1 ? " · "+labels[1] : "");
        }

        // Use the same resource keys as the finder, never the approximate display name.
        internal Role FinderRole(SkinChoice choice)
        {
            string first=choice.Key, second=choice.OtherForm;
            if(choice.Type==SkinPairs.Label)
            {
                int split=first.IndexOf(" / ",StringComparison.Ordinal);
                if(split>0)
                {
                    second=first.Substring(split+3);
                    first=first.Substring(0,split);
                }
            }
            Role a=AssetRole(first);
            if(second==null) return a;
            Role b=AssetRole(second);
            return a!=null && b!=null && a!=b ? null : a ?? b;
        }

        Role AssetRole(string key)
        {
            Role role;
            if(!byAsset.TryGetValue(key,out role)) byAsset.TryGetValue(SkinChoice.BaseKey(key),out role);
            return role;
        }

        Role Resolve(ModelInfo model)
        {
            if(model==null) return null;
            var variants = model.Spine!=null ? new[]{model.Live2D,model.Spine} : model.Forms ?? new[]{model};
            Role found=null;
            foreach(var m in variants)
            {
                if(m==null || string.IsNullOrEmpty(m.AssetName)) continue;
                string id=m.AssetName;
                int pos=id.LastIndexOf("_face_",StringComparison.OrdinalIgnoreCase);
                if(m.Kind=="face" && pos>0) id=id.Substring(0,pos);
                var role=AssetRole(id);
                if(role==null) continue;
                if(found!=null && role!=found) return null;
                found=role;
            }
            return found;
        }

        internal Func<ModelInfo,bool> GallerySearch(string text)
        {
            var words=FinderTerms(text).ToArray();
            if (words.Length==0) return model=>true;
            var roles=words.Select(FindTag).ToArray();
            return model=>{
                var role=Resolve(model);
                for (int i=0; i<words.Length; i++)
                {
                    if (role!=null && roles[i]!=null && roles[i].Contains(role)) continue;
                    if (words[i].StartsWith("#",StringComparison.Ordinal) ||
                        !AppUtil.MatchesSkin(words[i],model.KindLabel,model.SearchText,model.IsDual)) return false;
                }
                return true;
            };
        }
    }

    public sealed partial class MainForm
    {
        private WikiTags wiki = WikiTags.LoadDefault();
    }
}
