using System.Collections.Generic;

namespace Stashie.Classes;

public class FilterEditor
{
    public class FilterParent
    {
        public List<ParentMenu> ParentMenu;
    }

    public class ParentMenu
    {
        public List<Filter> Filters;
        public string MenuName;
    }

    public class Filter
    {
        public bool Affinity = false;
        public string FilterName;
        public string RawQuery;
        public bool Shifting = false;

        public string Id;                 // NEW: stable GUID; assigned on create/load
        public ConditionNode Conditions;  // NEW: optional structured tree (null => raw-only)

        // Runtime-only compile state for the builder; ignored by both serializers
        // (Newtonsoft for filter files, System.Text.Json for settings persistence).
        [Newtonsoft.Json.JsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore]
        public string _lastCompiled;

        [Newtonsoft.Json.JsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore]
        public bool? _lastCompileOk;
    }
}

public class FilterEditorOld
{
    public class FilterParent
    {
        public List<ParentMenu> ParentMenu;
    }

    public class ParentMenu
    {
        public List<Filter> Filters;
        public string MenuName;
    }

    public class Filter
    {
        public bool Affinity = false;
        public string FilterName;
        public List<string> RawQuery;
        public bool Shifting = false;
    }
}