using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

[Serializable]
public sealed class CampusPlace
{
    public string id, name, category, buildingNumber, mapNumber, college, function;
    public string[] aliases;
    public string sourceUrl, photoResource, photoUrl, photoScope, notes, locationEvidence;
    public string modelStatus;
    public int[] geometryComponentIds;
    public Vector3 position;
    public bool positionVerified;
    public string confidence;
}

/// <summary>A validated, searchable catalogue. Unknown positions stay in the directory only.</summary>
public sealed class CampusDirectory
{
    static readonly Regex BuildingQuery = new Regex(@"(?:第\s*)?(?<!\d)(\d+)\s*号\s*(?:教学\s*)?楼");
    static readonly Regex BuildingNumbers = new Regex(@"\d+");
    static readonly Regex WordSeparator = new Regex(@"\s+");
    static readonly Regex SearchPunctuation = new Regex(@"[\s\p{P}]+");

    [Serializable] private sealed class Document
    {
        public int schemaVersion;
        public string sourceDate, researchDate, sourceUrl, calibrationNote;
        public float modelMetersPerUnit, modelNorthYawDegrees;
        public bool northVerified;
        public string[] newStudentTourIds;
        public CampusPlace[] places;
    }
    readonly List<CampusPlace> places = new List<CampusPlace>();
    readonly Dictionary<string, CampusPlace> byId = new Dictionary<string, CampusPlace>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> searchText = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    readonly List<string> validationMessages = new List<string>();
    readonly List<string> categories = new List<string>();
    public IReadOnlyList<CampusPlace> Places => places;
    public IReadOnlyList<string> Categories => categories;
    public IReadOnlyList<string> ValidationMessages => validationMessages;
    public string SourceDate { get; private set; } = "资料日期未提供";
    public string CalibrationNote { get; private set; } = "模型位置待校准";
    public float ModelMetersPerUnit { get; private set; }
    public float ModelNorthYawDegrees { get; private set; }
    public bool NorthVerified { get; private set; }
    public IReadOnlyList<string> NewStudentTourIds { get; private set; } = Array.Empty<string>();

    public static CampusDirectory Load()
    {
        var resource = Resources.Load<TextAsset>("SmartCampus/campus-places");
        if (resource == null)
        {
            var empty = new CampusDirectory();
            empty.validationMessages.Add("尚未提供校园地点目录。");
            return empty;
        }
        return FromJson(resource.text);
    }
    public static CampusDirectory FromJson(string json)
    {
        var directory = new CampusDirectory();
        Document doc = null;
        try { if (!string.IsNullOrWhiteSpace(json)) doc = JsonUtility.FromJson<Document>(json); }
        catch (ArgumentException) { }
        if (doc == null || doc.places == null)
        {
            directory.validationMessages.Add("地点目录格式无效，需要 places 数组。");
            return directory;
        }
        directory.AddPlaces(doc.places, doc.sourceUrl);
        if (!string.IsNullOrWhiteSpace(doc.sourceDate)) directory.SourceDate = doc.sourceDate.Trim();
        else if (!string.IsNullOrWhiteSpace(doc.researchDate)) directory.SourceDate = "资料核验：" + doc.researchDate.Trim();
        if (!string.IsNullOrWhiteSpace(doc.calibrationNote)) directory.CalibrationNote = doc.calibrationNote.Trim();
        if (Finite(doc.modelMetersPerUnit) && doc.modelMetersPerUnit > 0f && doc.modelMetersPerUnit < 10000f)
            directory.ModelMetersPerUnit = doc.modelMetersPerUnit;
        directory.NorthVerified = doc.northVerified && Finite(doc.modelNorthYawDegrees);
        if (directory.NorthVerified) directory.ModelNorthYawDegrees = Mathf.Repeat(doc.modelNorthYawDegrees, 360f);
        var tour = new List<string>();
        if (doc.newStudentTourIds != null)
            foreach (string id in doc.newStudentTourIds)
            {
                var place = directory.Find(id);
                if (place != null && place.positionVerified && !tour.Contains(place.id)) tour.Add(place.id);
            }
        directory.NewStudentTourIds = tour;
        return directory;
    }
    // Also supports importing a verified catalogue assembled by an editor tool.
    public static CampusDirectory FromPlaces(IEnumerable<CampusPlace> source)
    {
        var directory = new CampusDirectory();
        directory.AddPlaces(source, null);
        return directory;
    }
    void AddPlaces(IEnumerable<CampusPlace> source, string defaultSource)
    {
        if (source == null) return;
        foreach (var entry in source)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.id) || string.IsNullOrWhiteSpace(entry.name))
            { validationMessages.Add("忽略缺少 id 或名称的地点。"); continue; }
            string id = entry.id.Trim();
            if (byId.ContainsKey(id)) { validationMessages.Add("忽略重复地点 id：" + id); continue; }
            var place = new CampusPlace {
                id = id, name = entry.name.Trim(), category = Clean(entry.category, "其他"),
                buildingNumber = Clean(entry.buildingNumber), mapNumber = Clean(entry.mapNumber), college = Clean(entry.college), function = Clean(entry.function),
                aliases = entry.aliases == null ? Array.Empty<string>() : (string[])entry.aliases.Clone(),
                sourceUrl = OfficialUrl(string.IsNullOrWhiteSpace(entry.sourceUrl) ? defaultSource : entry.sourceUrl),
                photoUrl = OfficialUrl(entry.photoUrl), photoResource = SafeResource(entry.photoResource),
                photoScope = Clean(entry.photoScope), notes = Clean(entry.notes), locationEvidence = Clean(entry.locationEvidence),
                modelStatus = Clean(entry.modelStatus, "unknown"),
                geometryComponentIds = entry.geometryComponentIds == null ? Array.Empty<int>() : (int[])entry.geometryComponentIds.Clone(),
                position = entry.position, positionVerified = entry.positionVerified, confidence = Clean(entry.confidence, "待核实")
            };
            if (place.positionVerified && (string.IsNullOrEmpty(place.sourceUrl) ||
                string.IsNullOrWhiteSpace(entry.confidence) || !ValidPosition(place.position)))
            {
                place.positionVerified = false;
                validationMessages.Add(place.name + "：位置证据不完整，已取消地图定位。");
            }
            if (!place.positionVerified) place.confidence = string.IsNullOrWhiteSpace(entry.confidence) ? "位置待核实" : entry.confidence;
            places.Add(place); byId.Add(id, place);
            if (!categories.Contains(place.category)) categories.Add(place.category);
            var haystack = new StringBuilder(place.name + " " + place.category + " " + place.college + " " + place.function + " " + place.buildingNumber + " " + place.buildingNumber + "号楼 " + place.mapNumber + " 地图编号" + place.mapNumber);
            foreach (string alias in place.aliases) haystack.Append(' ').Append(alias);
            // Equivalent written forms of sourced canteen identities, not new factual aliases.
            for (int n = 1; n <= 3; n++)
                if (place.id == "canteen_" + n)
                    haystack.Append(' ').Append(n).Append("食堂 食堂").Append(n).Append(" 第").Append(n).Append("食堂 第").Append(n).Append("餐厅");
            searchText[id] = Normalize(haystack.ToString());
        }
    }
    public CampusPlace Find(string id)
    {
        CampusPlace place;
        return !string.IsNullOrWhiteSpace(id) && byId.TryGetValue(id.Trim(), out place) ? place : null;
    }
    public IReadOnlyList<CampusPlace> Search(string query = "", string category = "", bool onlyVerifiedPositions = false)
    {
        string queryText = FoldFullWidth(query ?? "").Trim();
        var requestedBuildings = new List<int>();
        // A numbered-building request uses the evidenced buildingNumber field only.
        // Plain substring search would make 9号楼 also return 19/39号楼.
        bool invalidBuildingNumber = false;
        queryText = BuildingQuery.Replace(queryText, match => {
            if (int.TryParse(match.Groups[1].Value, out int number)) requestedBuildings.Add(number);
            else invalidBuildingNumber = true;
            return " ";
        });
        if (invalidBuildingNumber) return Array.Empty<CampusPlace>();

        var tokens = new List<string>();
        foreach (string term in WordSeparator.Split(queryText))
        {
            string token = Normalize(term);
            if (token.Length > 0) tokens.Add(token);
        }
        bool allCategories = string.IsNullOrWhiteSpace(category) || category == "全部" || category == "全部地点";
        var result = new List<CampusPlace>();
        foreach (var place in places)
        {
            if (onlyVerifiedPositions && !place.positionVerified) continue;
            if (!allCategories && !string.Equals(place.category, category, StringComparison.OrdinalIgnoreCase)) continue;
            bool matches = true;
            foreach (int number in requestedBuildings)
                if (!HasBuildingNumber(place.buildingNumber, number)) { matches = false; break; }
            if (!matches) continue;
            string indexedText = searchText[place.id];
            foreach (string token in tokens)
            {
                if (!indexedText.Contains(token) && !CollegeAbbreviationMatches(place.college, token))
                { matches = false; break; }
            }
            if (matches) result.Add(place);
        }
        return result;
    }
    static bool HasBuildingNumber(string value, int requested)
    {
        foreach (Match match in BuildingNumbers.Matches(FoldFullWidth(value ?? "")))
        {
            int number;
            if (int.TryParse(match.Value, out number) && number == requested) return true;
        }
        return false;
    }
    static bool CollegeAbbreviationMatches(string college, string query)
    {
        // E.g. 信息学院 -> 信息科学技术学院. Match only within an explicitly sourced
        // college field, so an abbreviation never assigns a building to another college.
        if (query.Length < 4 || !query.EndsWith("学院", StringComparison.Ordinal)) return false;
        string full = Normalize(college);
        int at = 0;
        foreach (char letter in query)
        {
            at = full.IndexOf(letter, at);
            if (at < 0) return false;
            at++;
        }
        return true;
    }
    public static string OfficialUrl(string raw)
    {
        Uri uri;
        if (string.IsNullOrWhiteSpace(raw) || !Uri.TryCreate(raw.Trim(), UriKind.Absolute, out uri)) return "";
        if ((uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !uri.IsDefaultPort) return "";
        return uri.Host.Equals("ntu.edu.cn", StringComparison.OrdinalIgnoreCase) ||
            uri.Host.EndsWith(".ntu.edu.cn", StringComparison.OrdinalIgnoreCase) ? uri.AbsoluteUri : "";
    }
    static string SafeResource(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        path = path.Trim().Replace('\\', '/');
        return path.StartsWith("/") || path.Contains("..") || path.Contains(":") ? "" : path;
    }
    static string Clean(string value, string fallback = "") { return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim(); }
    static string Normalize(string value) => SearchPunctuation.Replace(FoldFullWidth(value ?? ""), "").ToLowerInvariant();

    static string FoldFullWidth(string value)
    {
        char[] folded = null;
        for (int index = 0; index < value.Length; index++)
        {
            char character = value[index];
            if (character == '\u3000') character = ' ';
            else if (character >= '\uFF01' && character <= '\uFF5E') character = (char)(character - 0xFEE0);
            else continue;

            if (folded == null) folded = value.ToCharArray();
            folded[index] = character;
        }
        return folded == null ? value : new string(folded);
    }

    static bool Finite(float n) { return !float.IsNaN(n) && !float.IsInfinity(n); }
    static bool ValidPosition(Vector3 p)
    {
        return Finite(p.x) && Finite(p.y) && Finite(p.z) &&
            Math.Abs(p.x) < 10000000f && Math.Abs(p.y) < 10000000f && Math.Abs(p.z) < 10000000f &&
            (Math.Abs(p.x) > 0.0001f || Math.Abs(p.y) > 0.0001f || Math.Abs(p.z) > 0.0001f);
    }
}
