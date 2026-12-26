using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;
using Newtonsoft.Json.Linq;

namespace Commander.Services
{
    /// <summary>Turns a Scryfall card object into a <see cref="CardDefinition"/>.</summary>
    public static class ScryfallCardParser
    {
        public static CardDefinition Parse(JObject json)
        {
            var faceObjects = (json["card_faces"] as JArray)?.OfType<JObject>().ToList() ?? new List<JObject>();
            var front = faceObjects.FirstOrDefault();

            // Multi-face layouts omit some root fields, and reversible cards even omit oracle_id, cmc and type_line.
            JToken RootOrFront(string field) => IsPresent(json[field]) ? json[field] : front?[field];

            var oracleText = Text(json["oracle_text"])
                ?? string.Join("\n//\n", faceObjects.Select(f => Text(f["oracle_text"]) ?? ""));

            return new CardDefinition
            {
                Id = Text(json["id"]) ?? "",
                OracleId = Text(RootOrFront("oracle_id")) ?? "",
                Name = Text(json["name"]) ?? "",
                Layout = Text(json["layout"]) ?? "",
                SetCode = Text(json["set"]) ?? "",
                CollectorNumber = Text(json["collector_number"]) ?? "",
                ManaCost = Text(RootOrFront("mana_cost")) ?? "",
                Cmc = Number(RootOrFront("cmc")),
                TypeLine = Text(RootOrFront("type_line")) ?? "",
                OracleText = oracleText,
                Colors = Strings(RootOrFront("colors")),
                ColorIdentity = Strings(json["color_identity"]),
                Keywords = Strings(json["keywords"]),
                Power = Text(RootOrFront("power")),
                Toughness = Text(RootOrFront("toughness")),
                Loyalty = Text(RootOrFront("loyalty")),
                Defense = Text(RootOrFront("defense")),
                Artist = Text(RootOrFront("artist")) ?? "",
                TokenIds = (json["all_parts"] as JArray)?.OfType<JObject>().Where(p => Text(p["component"]) == "token" || Text(p["component"]) == "meld_result").Select(p => Text(p["id"]))
                    .Where(id => id != null).ToArray() ?? (Text(json["name"]) == "Garth One-Eye" ? CopiedByGarth : Array.Empty<string>()),
                Legalities = ParseLegalities(json["legalities"] as JObject),
                ImageUris = ParseImages(json["image_uris"] as JObject),
                CardFaces = faceObjects.Select(ParseFace).ToArray()
            };
        }

        /// <summary>
        /// Printings of Disenchant, Braingeyser, Terror, Shivan Dragon, Regrowth and Black Lotus. Garth One-Eye makes copies of them by their
        /// names, but Scryfall does not list them as parts of him.
        /// </summary>
        private static readonly string[] CopiedByGarth =
        {
            "7ac43e16-8b14-46f2-877a-600ea918766b", "23b33d16-dbaa-4742-9317-eac745f772ac", "a3870eba-4e8f-414d-817c-14ec97f6a93c",
            "702c4781-670b-49ae-b511-90ed119841b0", "d771fc5d-b9a1-4637-8241-3f54616b64af", "bd8fa327-dd41-4737-8f19-2cf5eb1f7cdd"
        };

        private static CardFace ParseFace(JObject json) => new CardFace
        {
            Name = Text(json["name"]) ?? "",
            ManaCost = Text(json["mana_cost"]) ?? "",
            TypeLine = Text(json["type_line"]) ?? "",
            OracleText = Text(json["oracle_text"]) ?? "",
            Colors = Strings(json["colors"]),
            Power = Text(json["power"]),
            Toughness = Text(json["toughness"]),
            Loyalty = Text(json["loyalty"]),
            Defense = Text(json["defense"]),
            ImageUris = ParseImages(json["image_uris"] as JObject)
        };

        private static CardImageUris ParseImages(JObject json) => json == null ? null : new CardImageUris
        {
            Small = Text(json["small"]),
            Normal = Text(json["normal"]),
            Large = Text(json["large"]),
            Png = Text(json["png"]),
            ArtCrop = Text(json["art_crop"])
        };

        private static Dictionary<string, string> ParseLegalities(JObject json)
        {
            var result = new Dictionary<string, string>();
            if (json == null) return result;
            foreach (var property in json.Properties())
            {
                if (IsPresent(property.Value)) result[property.Name] = Text(property.Value);
            }
            return result;
        }

        private static bool IsPresent(JToken token) => token != null && token.Type != JTokenType.Null;

        private static string Text(JToken token) => token is JValue value ? value.Value?.ToString() : null;

        private static double Number(JToken token) =>
            token != null && (token.Type == JTokenType.Float || token.Type == JTokenType.Integer) ? token.Value<double>() : 0;

        private static string[] Strings(JToken token) =>
            (token as JArray)?.Select(Text).Where(s => s != null).ToArray() ?? Array.Empty<string>();
    }
}
