using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

public class LcfReader {
    private readonly byte[] _data;
    public int Pos;
    public readonly int End;
    private static readonly Encoding Gbk = Encoding.GetEncoding(936);

    public LcfReader(byte[] data, int start = 0, int length = -1) {
        _data = data;
        Pos = start;
        End = (length < 0) ? data.Length : start + length;
    }

    public bool Eof { get { return Pos >= End; } }

    public int ReadByte() {
        if (Pos >= End) throw new EndOfStreamException("Unexpected EOF at " + Pos);
        return _data[Pos++];
    }

    public int ReadBer() {
        uint result = 0;
        int b;
        do {
            b = ReadByte();
            result = (result << 7) | (uint)(b & 0x7F);
        } while ((b & 0x80) != 0);
        return unchecked((int)result);
    }

    public byte[] ReadBytes(int len) {
        if (Pos + len > End) len = Math.Max(0, End - Pos);
        var buf = new byte[len];
        Buffer.BlockCopy(_data, Pos, buf, 0, len);
        Pos += len;
        return buf;
    }

    public string ReadString(int len) {
        var bytes = ReadBytes(len);
        return Gbk.GetString(bytes);
    }

    public string ReadLcfString() {
        int len = ReadBer();
        return ReadString(len);
    }

    public int ReadUInt16LE() {
        int lo = ReadByte();
        int hi = ReadByte();
        return lo | (hi << 8);
    }

    public int ReadInt32LE() {
        int b0 = ReadByte(), b1 = ReadByte(), b2 = ReadByte(), b3 = ReadByte();
        return b0 | (b1 << 8) | (b2 << 16) | (b3 << 24);
    }

    public LcfReader Slice(int len) {
        var r = new LcfReader(_data, Pos, Math.Min(len, End - Pos));
        Pos = Math.Min(End, Pos + len);
        return r;
    }

    public void Skip(int len) {
        Pos = Math.Min(End, Pos + len);
    }
}

public static class RuinaExtractor {
    private static List<Dictionary<string, object>> ReadEventCommands(LcfReader r) {
        var cmds = new List<Dictionary<string, object>>();
        while (!r.Eof) {
            int code = r.ReadBer();
            int indent = r.ReadBer();
            string str = r.ReadLcfString();
            int pCount = r.ReadBer();
            var prms = new List<int>(pCount);
            for (int i = 0; i < pCount; i++) prms.Add(r.ReadBer());
            if (code == 0 && indent == 0 && str.Length == 0 && pCount == 0) {
                cmds.Add(new Dictionary<string, object> {
                    {"code", 0}, {"indent", 0}, {"str", ""}, {"params", prms}
                });
                break;
            }
            cmds.Add(new Dictionary<string, object> {
                {"code", code}, {"indent", indent}, {"str", str}, {"params", prms}
            });
        }
        return cmds;
    }

    private static Dictionary<string, object> ReadAudio(LcfReader r) {
        var d = new Dictionary<string, object> {
            {"name", ""}, {"fadein", 0}, {"volume", 100}, {"tempo", 100}, {"balance", 50}
        };
        while (!r.Eof) {
            int id = r.ReadBer();
            if (id == 0) break;
            int len = r.ReadBer();
            var c = r.Slice(len);
            switch (id) {
                case 0x01: d["name"] = c.ReadString(len); break;
                case 0x02: d["fadein"] = c.ReadBer(); break;
                case 0x03: d["volume"] = c.ReadBer(); break;
                case 0x04: d["tempo"] = c.ReadBer(); break;
                case 0x05: d["balance"] = c.ReadBer(); break;
            }
        }
        return d;
    }

    private static Dictionary<string, object> ReadMoveRoute(LcfReader r) {
        var d = new Dictionary<string, object> {
            {"commands", new List<int>()}, {"repeat", true}, {"skippable", false}
        };
        while (!r.Eof) {
            int id = r.ReadBer();
            if (id == 0) break;
            int len = r.ReadBer();
            var c = r.Slice(len);
            switch (id) {
                case 0x0B: /* length */ break;
                case 0x0C:
                    var list = new List<int>();
                    while (!c.Eof) list.Add(c.ReadByte());
                    d["commands"] = list;
                    break;
                case 0x15: d["repeat"] = c.ReadBer() != 0; break;
                case 0x16: d["skippable"] = c.ReadBer() != 0; break;
            }
        }
        return d;
    }

    public static Dictionary<string, object> ParseLmt(string path) {
        var r = new LcfReader(File.ReadAllBytes(path));
        string header = r.ReadLcfString();
        int mapCount = r.ReadBer();
        var maps = new Dictionary<string, object>();
        for (int i = 0; i < mapCount; i++) {
            int mapId = r.ReadBer();
            var info = new Dictionary<string, object> {
                {"id", mapId}, {"name", ""}, {"parentId", 0}, {"indentation", 0}, {"type", 0},
                {"bgmType", 0}, {"bgm", null}, {"backdropType", 0}, {"backdrop", ""},
                {"teleport", 0}, {"escape", 0}, {"save", 0}, {"encounters", new List<int>()}, {"encounterSteps", 25}
            };
            while (!r.Eof) {
                int cid = r.ReadBer();
                if (cid == 0) break;
                int clen = r.ReadBer();
                var c = r.Slice(clen);
                switch (cid) {
                    case 0x01: info["name"] = c.ReadString(clen); break;
                    case 0x02: info["parentId"] = c.ReadBer(); break;
                    case 0x03: info["indentation"] = c.ReadBer(); break;
                    case 0x04: info["type"] = c.ReadBer(); break;
                    case 0x0B: info["bgmType"] = c.ReadBer(); break;
                    case 0x0C: info["bgm"] = ReadAudio(c); break;
                    case 0x15: info["backdropType"] = c.ReadBer(); break;
                    case 0x16: info["backdrop"] = c.ReadString(clen); break;
                    case 0x1F: info["teleport"] = c.ReadBer(); break;
                    case 0x20: info["escape"] = c.ReadBer(); break;
                    case 0x21: info["save"] = c.ReadBer(); break;
                    case 0x29:
                        int ec = c.ReadBer();
                        var encs = new List<int>();
                        for (int e = 0; e < ec; e++) {
                            int eid = c.ReadBer();
                            int troopId = 0;
                            while (!c.Eof) {
                                int scid = c.ReadBer();
                                if (scid == 0) break;
                                int sclen = c.ReadBer();
                                var sc = c.Slice(sclen);
                                if (scid == 0x01) troopId = sc.ReadBer();
                            }
                            if (troopId > 0) encs.Add(troopId);
                        }
                        info["encounters"] = encs;
                        break;
                    case 0x2C: info["encounterSteps"] = c.ReadBer(); break;
                }
            }
            maps[mapId.ToString()] = info;
        }
        int orderCount = r.ReadBer();
        var order = new List<int>();
        for (int i = 0; i < orderCount; i++) order.Add(r.ReadBer());
        int activeNode = r.ReadBer();
        var start = new Dictionary<string, object> {
            {"partyMapId", 0}, {"partyX", 0}, {"partyY", 0}
        };
        while (!r.Eof) {
            int cid = r.ReadBer();
            if (cid == 0) break;
            int clen = r.ReadBer();
            var c = r.Slice(clen);
            switch (cid) {
                case 0x01: start["partyMapId"] = c.ReadBer(); break;
                case 0x02: start["partyX"] = c.ReadBer(); break;
                case 0x03: start["partyY"] = c.ReadBer(); break;
            }
        }
        return new Dictionary<string, object> {
            {"header", header}, {"maps", maps}, {"treeOrder", order}, {"activeNode", activeNode}, {"start", start}
        };
    }

    public static Dictionary<string, object> ParseLmu(string path) {
        var r = new LcfReader(File.ReadAllBytes(path));
        string header = r.ReadLcfString();
        var map = new Dictionary<string, object> {
            {"header", header}, {"chipsetId", 1}, {"width", 20}, {"height", 15},
            {"scrollType", 0}, {"parallaxFlag", false}, {"parallaxName", ""},
            {"parallaxLoopX", false}, {"parallaxLoopY", false},
            {"parallaxAutoLoopX", false}, {"parallaxSX", 0},
            {"parallaxAutoLoopY", false}, {"parallaxSY", 0},
            {"lowerLayer", new List<int>()}, {"upperLayer", new List<int>()},
            {"events", new List<Dictionary<string, object>>()}
        };
        while (!r.Eof) {
            int cid = r.ReadBer();
            if (cid == 0) break;
            int clen = r.ReadBer();
            var c = r.Slice(clen);
            switch (cid) {
                case 0x01: map["chipsetId"] = c.ReadBer(); break;
                case 0x02: map["width"] = c.ReadBer(); break;
                case 0x03: map["height"] = c.ReadBer(); break;
                case 0x0B: map["scrollType"] = c.ReadBer(); break;
                case 0x1F: map["parallaxFlag"] = c.ReadBer() != 0; break;
                case 0x20: map["parallaxName"] = c.ReadString(clen); break;
                case 0x21: map["parallaxLoopX"] = c.ReadBer() != 0; break;
                case 0x22: map["parallaxLoopY"] = c.ReadBer() != 0; break;
                case 0x23: map["parallaxAutoLoopX"] = c.ReadBer() != 0; break;
                case 0x24: map["parallaxSX"] = c.ReadBer(); break;
                case 0x25: map["parallaxAutoLoopY"] = c.ReadBer() != 0; break;
                case 0x26: map["parallaxSY"] = c.ReadBer(); break;
                case 0x47:
                    var lower = new List<int>(clen / 2);
                    for (int i = 0; i + 1 < clen; i += 2) lower.Add(c.ReadUInt16LE());
                    map["lowerLayer"] = lower;
                    break;
                case 0x48:
                    var upper = new List<int>(clen / 2);
                    for (int i = 0; i + 1 < clen; i += 2) upper.Add(c.ReadUInt16LE());
                    map["upperLayer"] = upper;
                    break;
                case 0x51:
                    int evCount = c.ReadBer();
                    var events = new List<Dictionary<string, object>>(evCount);
                    for (int i = 0; i < evCount; i++) {
                        int evId = c.ReadBer();
                        var ev = new Dictionary<string, object> {
                            {"id", evId}, {"name", ""}, {"x", 0}, {"y", 0},
                            {"pages", new List<Dictionary<string, object>>()}
                        };
                        while (!c.Eof) {
                            int ecid = c.ReadBer();
                            if (ecid == 0) break;
                            int eclen = c.ReadBer();
                            var ec = c.Slice(eclen);
                            switch (ecid) {
                                case 0x01: ev["name"] = ec.ReadString(eclen); break;
                                case 0x02: ev["x"] = ec.ReadBer(); break;
                                case 0x03: ev["y"] = ec.ReadBer(); break;
                                case 0x05:
                                    int pCount = ec.ReadBer();
                                    var pages = new List<Dictionary<string, object>>(pCount);
                                    for (int p = 0; p < pCount; p++) {
                                        int pid = ec.ReadBer();
                                        var page = new Dictionary<string, object> {
                                            {"id", pid},
                                            {"condition", new Dictionary<string, object> {
                                                {"flags", 0}, {"switchA", 1}, {"switchB", 1},
                                                {"varId", 1}, {"varVal", 0}, {"itemId", 1}, {"actorId", 1}, {"timerSec", 0}
                                            }},
                                            {"characterName", ""}, {"characterIndex", 0}, {"characterDirection", 2},
                                            {"characterPattern", 1}, {"translucent", false},
                                            {"moveType", 0}, {"moveFrequency", 3}, {"trigger", 0},
                                            {"layer", 0}, {"overlapForbidden", false}, {"animationType", 0}, {"moveSpeed", 3},
                                            {"commands", new List<Dictionary<string, object>>()}
                                        };
                                        while (!ec.Eof) {
                                            int pcid = ec.ReadBer();
                                            if (pcid == 0) break;
                                            int pclen = ec.ReadBer();
                                            var pc = ec.Slice(pclen);
                                            switch (pcid) {
                                                case 0x02:
                                                    var cond = (Dictionary<string, object>)page["condition"];
                                                    while (!pc.Eof) {
                                                        int ccid = pc.ReadBer();
                                                        if (ccid == 0) break;
                                                        int cclen = pc.ReadBer();
                                                        var cc = pc.Slice(cclen);
                                                        switch (ccid) {
                                                            case 0x01: cond["flags"] = cc.ReadBer(); break;
                                                            case 0x02: cond["switchA"] = cc.ReadBer(); break;
                                                            case 0x03: cond["switchB"] = cc.ReadBer(); break;
                                                            case 0x04: cond["varId"] = cc.ReadBer(); break;
                                                            case 0x05: cond["varVal"] = cc.ReadBer(); break;
                                                            case 0x06: cond["itemId"] = cc.ReadBer(); break;
                                                            case 0x07: cond["actorId"] = cc.ReadBer(); break;
                                                            case 0x08: cond["timerSec"] = cc.ReadBer(); break;
                                                        }
                                                    }
                                                    break;
                                                case 0x15: page["characterName"] = pc.ReadString(pclen); break;
                                                case 0x16: page["characterIndex"] = pc.ReadBer(); break;
                                                case 0x17: page["characterDirection"] = pc.ReadBer(); break;
                                                case 0x18: page["characterPattern"] = pc.ReadBer(); break;
                                                case 0x19: page["translucent"] = pc.ReadBer() != 0; break;
                                                case 0x1F: page["moveType"] = pc.ReadBer(); break;
                                                case 0x20: page["moveFrequency"] = pc.ReadBer(); break;
                                                case 0x21: page["trigger"] = pc.ReadBer(); break;
                                                case 0x22: page["layer"] = pc.ReadBer(); break;
                                                case 0x23: page["overlapForbidden"] = pc.ReadBer() != 0; break;
                                                case 0x24: page["animationType"] = pc.ReadBer(); break;
                                                case 0x25: page["moveSpeed"] = pc.ReadBer(); break;
                                                case 0x29: page["moveRoute"] = ReadMoveRoute(pc); break;
                                                case 0x34: page["commands"] = ReadEventCommands(pc); break;
                                            }
                                        }
                                        pages.Add(page);
                                    }
                                    ev["pages"] = pages;
                                    break;
                            }
                        }
                        events.Add(ev);
                    }
                    map["events"] = events;
                    break;
            }
        }
        return map;
    }

    public static Dictionary<string, object> ParseLdb(string path) {
        var r = new LcfReader(File.ReadAllBytes(path));
        string header = r.ReadLcfString();
        var db = new Dictionary<string, object> { {"header", header} };

        while (!r.Eof) {
            int cid = r.ReadBer();
            if (cid == 0) break;
            int clen = r.ReadBer();
            var c = r.Slice(clen);
            switch (cid) {
                case 0x0B: db["actors"] = ParseActors(c); break;
                case 0x0C: db["skills"] = ParseSkills(c); break;
                case 0x0D: db["items"] = ParseItems(c); break;
                case 0x0E: db["enemies"] = ParseEnemies(c); break;
                case 0x0F: db["troops"] = ParseTroops(c); break;
                case 0x11: db["attributes"] = ParseAttributes(c); break;
                case 0x12: db["states"] = ParseStates(c); break;
                case 0x14: db["chipsets"] = ParseChipsets(c); break;
                case 0x15: db["terms"] = ParseTerms(c); break;
                case 0x16: db["system"] = ParseSystem(c); break;
                case 0x17: db["switches"] = ParseNamedList(c); break;
                case 0x18: db["variables"] = ParseNamedList(c); break;
                case 0x19: db["commonEvents"] = ParseCommonEvents(c); break;
            }
        }
        return db;
    }

    private static List<Dictionary<string, object>> ParseActors(LcfReader r) {
        int count = r.ReadBer();
        var list = new List<Dictionary<string, object>>(count);
        for (int i = 0; i < count; i++) {
            int id = r.ReadBer();
            var a = new Dictionary<string, object> {
                {"id", id}, {"name", ""}, {"title", ""}, {"characterName", ""}, {"characterIndex", 0},
                {"faceName", ""}, {"faceIndex", 0}, {"initLevel", 1}, {"finalLevel", 50},
                {"criticalHit", true}, {"criticalChance", 30}, {"twoWeapon", false}, {"lockEquipment", false},
                {"expBase", 30}, {"expInflation", 30}, {"expCorrection", 0},
                {"parameters", new Dictionary<string, List<int>>()},
                {"initialEquipment", new List<int>()},
                {"skills", new List<Dictionary<string, object>>()}
            };
            while (!r.Eof) {
                int cid = r.ReadBer();
                if (cid == 0) break;
                int clen = r.ReadBer();
                var c = r.Slice(clen);
                switch (cid) {
                    case 0x01: a["name"] = c.ReadString(clen); break;
                    case 0x02: a["title"] = c.ReadString(clen); break;
                    case 0x03: a["characterName"] = c.ReadString(clen); break;
                    case 0x04: a["characterIndex"] = c.ReadBer(); break;
                    case 0x07: a["initLevel"] = c.ReadBer(); break;
                    case 0x08: a["finalLevel"] = c.ReadBer(); break;
                    case 0x09: a["criticalHit"] = c.ReadBer() != 0; break;
                    case 0x0A: a["criticalChance"] = c.ReadBer(); break;
                    case 0x0F: a["faceName"] = c.ReadString(clen); break;
                    case 0x10: a["faceIndex"] = c.ReadBer(); break;
                    case 0x15: a["twoWeapon"] = c.ReadBer() != 0; break;
                    case 0x16: a["lockEquipment"] = c.ReadBer() != 0; break;
                    case 0x1F:
                        int perStat = clen / 12; // 6 stats * 2 bytes each
                        var pdict = new Dictionary<string, List<int>>();
                        string[] names = { "maxHp", "maxMp", "atk", "def", "spi", "agi" };
                        for (int s = 0; s < 6; s++) {
                            var arr = new List<int>(perStat);
                            for (int lv = 0; lv < perStat; lv++) arr.Add(c.ReadUInt16LE());
                            pdict[names[s]] = arr;
                        }
                        a["parameters"] = pdict;
                        break;
                    case 0x29: a["expBase"] = c.ReadBer(); break;
                    case 0x2A: a["expInflation"] = c.ReadBer(); break;
                    case 0x2B: a["expCorrection"] = c.ReadBer(); break;
                    case 0x33:
                        var eq = new List<int>();
                        for (int k = 0; k < 5 && !c.Eof; k++) eq.Add(c.ReadUInt16LE());
                        a["initialEquipment"] = eq;
                        break;
                    case 0x3F:
                        int sc = c.ReadBer();
                        var sks = new List<Dictionary<string, object>>();
                        for (int k = 0; k < sc; k++) {
                            int lid = c.ReadBer();
                            int lv = 1, sid = 1;
                            while (!c.Eof) {
                                int scid = c.ReadBer();
                                if (scid == 0) break;
                                int sclen = c.ReadBer();
                                var scR = c.Slice(sclen);
                                if (scid == 0x01) lv = scR.ReadBer();
                                else if (scid == 0x02) sid = scR.ReadBer();
                            }
                            sks.Add(new Dictionary<string, object> { {"level", lv}, {"skillId", sid} });
                        }
                        a["skills"] = sks;
                        break;
                }
            }
            list.Add(a);
        }
        return list;
    }

    private static List<Dictionary<string, object>> ParseSkills(LcfReader r) {
        int count = r.ReadBer();
        var list = new List<Dictionary<string, object>>(count);
        for (int i = 0; i < count; i++) {
            int id = r.ReadBer();
            var s = new Dictionary<string, object> {
                {"id", id}, {"name", ""}, {"description", ""}, {"usingMsg1", ""}, {"usingMsg2", ""},
                {"type", 0}, {"spCost", 0}, {"scope", 0}, {"switchId", 1}, {"animationId", 0},
                {"physicalRate", 0}, {"magicalRate", 3}, {"variance", 4}, {"power", 0}, {"hit", 100},
                {"affectHp", false}, {"affectSp", false}, {"affectAtk", false}, {"affectDef", false},
                {"affectSpi", false}, {"affectAgi", false}, {"absorbDamage", false}, {"ignoreDefense", false},
                {"stateEffects", new List<int>()}, {"attributeEffects", new List<int>()}, {"affectAttrDefence", false}
            };
            while (!r.Eof) {
                int cid = r.ReadBer();
                if (cid == 0) break;
                int clen = r.ReadBer();
                var c = r.Slice(clen);
                switch (cid) {
                    case 0x01: s["name"] = c.ReadString(clen); break;
                    case 0x02: s["description"] = c.ReadString(clen); break;
                    case 0x03: s["usingMsg1"] = c.ReadString(clen); break;
                    case 0x04: s["usingMsg2"] = c.ReadString(clen); break;
                    case 0x08: s["type"] = c.ReadBer(); break;
                    case 0x0B: s["spCost"] = c.ReadBer(); break;
                    case 0x0C: s["scope"] = c.ReadBer(); break;
                    case 0x0D: s["switchId"] = c.ReadBer(); break;
                    case 0x0E: s["animationId"] = c.ReadBer(); break;
                    case 0x15: s["physicalRate"] = c.ReadBer(); break;
                    case 0x16: s["magicalRate"] = c.ReadBer(); break;
                    case 0x17: s["variance"] = c.ReadBer(); break;
                    case 0x18: s["power"] = c.ReadBer(); break;
                    case 0x19: s["hit"] = c.ReadBer(); break;
                    case 0x1F: s["affectHp"] = c.ReadBer() != 0; break;
                    case 0x20: s["affectSp"] = c.ReadBer() != 0; break;
                    case 0x21: s["affectAtk"] = c.ReadBer() != 0; break;
                    case 0x22: s["affectDef"] = c.ReadBer() != 0; break;
                    case 0x23: s["affectSpi"] = c.ReadBer() != 0; break;
                    case 0x24: s["affectAgi"] = c.ReadBer() != 0; break;
                    case 0x25: s["absorbDamage"] = c.ReadBer() != 0; break;
                    case 0x26: s["ignoreDefense"] = c.ReadBer() != 0; break;
                    case 0x2A:
                        var st = new List<int>();
                        for (int k = 0; k < clen; k++) if (c.ReadByte() != 0) st.Add(k + 1);
                        s["stateEffects"] = st;
                        break;
                    case 0x2C:
                        var at = new List<int>();
                        for (int k = 0; k < clen; k++) if (c.ReadByte() != 0) at.Add(k + 1);
                        s["attributeEffects"] = at;
                        break;
                    case 0x2D: s["affectAttrDefence"] = c.ReadBer() != 0; break;
                }
            }
            list.Add(s);
        }
        return list;
    }

    private static List<Dictionary<string, object>> ParseAttributes(LcfReader r) {
        int count = r.ReadBer();
        var list = new List<Dictionary<string, object>>(count);
        for (int i = 0; i < count; i++) {
            int id = r.ReadBer();
            var a = new Dictionary<string, object> {
                {"id", id}, {"name", ""}, {"type", 0},
                {"aRate", 200}, {"bRate", 150}, {"cRate", 100}, {"dRate", 50}, {"eRate", 0}
            };
            while (!r.Eof) {
                int cid = r.ReadBer();
                if (cid == 0) break;
                int clen = r.ReadBer();
                var c = r.Slice(clen);
                switch (cid) {
                    case 0x01: a["name"] = c.ReadString(clen); break;
                    case 0x02: a["type"] = c.ReadBer(); break;
                    case 0x0B: a["aRate"] = c.ReadBer(); break;
                    case 0x0C: a["bRate"] = c.ReadBer(); break;
                    case 0x0D: a["cRate"] = c.ReadBer(); break;
                    case 0x0E: a["dRate"] = c.ReadBer(); break;
                    case 0x0F: a["eRate"] = c.ReadBer(); break;
                }
            }
            list.Add(a);
        }
        return list;
    }

    private static List<Dictionary<string, object>> ParseItems(LcfReader r) {
        int count = r.ReadBer();
        var list = new List<Dictionary<string, object>>(count);
        for (int i = 0; i < count; i++) {
            int id = r.ReadBer();
            var it = new Dictionary<string, object> {
                {"id", id}, {"name", ""}, {"description", ""}, {"type", 0}, {"price", 0}, {"uses", 1},
                {"atkPoints1", 0}, {"defPoints1", 0}, {"spiPoints1", 0}, {"agiPoints1", 0},
                {"twoHanded", false}, {"spCost", 0}, {"hit", 90}, {"criticalHit", 0}, {"animationId", 0},
                {"preemptive", false}, {"dualAttack", false}, {"attackAll", false}, {"ignoreEvasion", false},
                {"preventCritical", false}, {"raiseEvasion", false}, {"halfSpCost", false}, {"noTerrainDamage", false},
                {"recoverHpRate", 0}, {"recoverHp", 0}, {"recoverSpRate", 0}, {"recoverSp", 0},
                {"entireParty", false}, {"occasionFieldOnly", false}, {"deadOnly", false},
                {"maxHpPoints", 0}, {"maxSpPoints", 0}, {"atkPoints2", 0}, {"defPoints2", 0}, {"spiPoints2", 0}, {"agiPoints2", 0},
                {"occasionFieldOnly2", false}, {"switchId", 1}, {"skillId", 1},
                {"actorSet", new List<int>()}, {"stateSet", new List<int>()}, {"attributeSet", new List<int>()}, {"stateChance", 0}
            };
            while (!r.Eof) {
                int cid = r.ReadBer();
                if (cid == 0) break;
                int clen = r.ReadBer();
                var c = r.Slice(clen);
                switch (cid) {
                    case 0x01: it["name"] = c.ReadString(clen); break;
                    case 0x02: it["description"] = c.ReadString(clen); break;
                    case 0x03: it["type"] = c.ReadBer(); break;
                    case 0x05: it["price"] = c.ReadBer(); break;
                    case 0x06: it["uses"] = c.ReadBer(); break;
                    case 0x0B: it["atkPoints1"] = c.ReadBer(); break;
                    case 0x0C: it["defPoints1"] = c.ReadBer(); break;
                    case 0x0D: it["spiPoints1"] = c.ReadBer(); break;
                    case 0x0E: it["agiPoints1"] = c.ReadBer(); break;
                    case 0x0F: it["twoHanded"] = c.ReadBer() != 0; break;
                    case 0x10: it["spCost"] = c.ReadBer(); break;
                    case 0x11: it["hit"] = c.ReadBer(); break;
                    case 0x12: it["criticalHit"] = c.ReadBer(); break;
                    case 0x14: it["animationId"] = c.ReadBer(); break;
                    case 0x15: it["preemptive"] = c.ReadBer() != 0; break;
                    case 0x16: it["dualAttack"] = c.ReadBer() != 0; break;
                    case 0x17: it["attackAll"] = c.ReadBer() != 0; break;
                    case 0x18: it["ignoreEvasion"] = c.ReadBer() != 0; break;
                    case 0x19: it["preventCritical"] = c.ReadBer() != 0; break;
                    case 0x1A: it["raiseEvasion"] = c.ReadBer() != 0; break;
                    case 0x1B: it["halfSpCost"] = c.ReadBer() != 0; break;
                    case 0x1C: it["noTerrainDamage"] = c.ReadBer() != 0; break;
                    case 0x1F: it["entireParty"] = c.ReadBer() != 0; break;
                    case 0x20: it["recoverHpRate"] = c.ReadBer(); break;
                    case 0x21: it["recoverHp"] = c.ReadBer(); break;
                    case 0x22: it["recoverSpRate"] = c.ReadBer(); break;
                    case 0x23: it["recoverSp"] = c.ReadBer(); break;
                    case 0x25: it["occasionFieldOnly"] = c.ReadBer() != 0; break;
                    case 0x26: it["deadOnly"] = c.ReadBer() != 0; break;
                    case 0x29: it["maxHpPoints"] = c.ReadBer(); break;
                    case 0x2A: it["maxSpPoints"] = c.ReadBer(); break;
                    case 0x2B: it["atkPoints2"] = c.ReadBer(); break;
                    case 0x2C: it["defPoints2"] = c.ReadBer(); break;
                    case 0x2D: it["spiPoints2"] = c.ReadBer(); break;
                    case 0x2E: it["agiPoints2"] = c.ReadBer(); break;
                    case 0x33: it["occasionFieldOnly2"] = c.ReadBer() != 0; break;
                    case 0x35: it["skillId"] = c.ReadBer(); break;
                    case 0x37: it["switchId"] = c.ReadBer(); break;
                    case 0x3E:
                        var aset = new List<int>();
                        for (int k = 0; k < clen; k++) if (c.ReadByte() != 0) aset.Add(k + 1);
                        it["actorSet"] = aset;
                        break;
                    case 0x40:
                        var sset = new List<int>();
                        for (int k = 0; k < clen; k++) if (c.ReadByte() != 0) sset.Add(k + 1);
                        it["stateSet"] = sset;
                        break;
                    case 0x42:
                        var atset = new List<int>();
                        for (int k = 0; k < clen; k++) if (c.ReadByte() != 0) atset.Add(k + 1);
                        it["attributeSet"] = atset;
                        break;
                    case 0x43: it["stateChance"] = c.ReadBer(); break;
                }
            }
            list.Add(it);
        }
        return list;
    }

    private static List<Dictionary<string, object>> ParseEnemies(LcfReader r) {
        int count = r.ReadBer();
        var list = new List<Dictionary<string, object>>(count);
        for (int i = 0; i < count; i++) {
            int id = r.ReadBer();
            var en = new Dictionary<string, object> {
                {"id", id}, {"name", ""}, {"battlerName", ""}, {"battlerHue", 0},
                {"maxHp", 10}, {"maxSp", 10}, {"atk", 10}, {"def", 10}, {"spi", 10}, {"agi", 10},
                {"exp", 0}, {"gold", 0}, {"dropId", 0}, {"dropProb", 100},
                {"criticalHit", false}, {"criticalChance", 30},
                {"actions", new List<Dictionary<string, object>>()}
            };
            while (!r.Eof) {
                int cid = r.ReadBer();
                if (cid == 0) break;
                int clen = r.ReadBer();
                var c = r.Slice(clen);
                switch (cid) {
                    case 0x01: en["name"] = c.ReadString(clen); break;
                    case 0x02: en["battlerName"] = c.ReadString(clen); break;
                    case 0x03: en["battlerHue"] = c.ReadBer(); break;
                    case 0x04: en["maxHp"] = c.ReadBer(); break;
                    case 0x05: en["maxSp"] = c.ReadBer(); break;
                    case 0x06: en["atk"] = c.ReadBer(); break;
                    case 0x07: en["def"] = c.ReadBer(); break;
                    case 0x08: en["spi"] = c.ReadBer(); break;
                    case 0x09: en["agi"] = c.ReadBer(); break;
                    case 0x0B: en["exp"] = c.ReadBer(); break;
                    case 0x0C: en["gold"] = c.ReadBer(); break;
                    case 0x0D: en["dropId"] = c.ReadBer(); break;
                    case 0x0E: en["dropProb"] = c.ReadBer(); break;
                    case 0x15: en["criticalHit"] = c.ReadBer() != 0; break;
                    case 0x16: en["criticalChance"] = c.ReadBer(); break;
                    case 0x2A:
                        int ac = c.ReadBer();
                        var acts = new List<Dictionary<string, object>>();
                        for (int k = 0; k < ac; k++) {
                            int aid = c.ReadBer();
                            var act = new Dictionary<string, object> {
                                {"kind", 0}, {"basic", 0}, {"skillId", 1}, {"rating", 50},
                                {"conditionType", 0}, {"conditionParam1", 0}, {"conditionParam2", 0}
                            };
                            while (!c.Eof) {
                                int acid = c.ReadBer();
                                if (acid == 0) break;
                                int aclen = c.ReadBer();
                                var acR = c.Slice(aclen);
                                switch (acid) {
                                    case 0x01: act["kind"] = acR.ReadBer(); break;
                                    case 0x02: act["basic"] = acR.ReadBer(); break;
                                    case 0x03: act["skillId"] = acR.ReadBer(); break;
                                    case 0x05: act["conditionType"] = acR.ReadBer(); break;
                                    case 0x06: act["conditionParam1"] = acR.ReadBer(); break;
                                    case 0x07: act["conditionParam2"] = acR.ReadBer(); break;
                                    case 0x0D: act["rating"] = acR.ReadBer(); break;
                                }
                            }
                            acts.Add(act);
                        }
                        en["actions"] = acts;
                        break;
                }
            }
            list.Add(en);
        }
        return list;
    }

    private static List<Dictionary<string, object>> ParseTroops(LcfReader r) {
        int count = r.ReadBer();
        var list = new List<Dictionary<string, object>>(count);
        for (int i = 0; i < count; i++) {
            int id = r.ReadBer();
            var tr = new Dictionary<string, object> {
                {"id", id}, {"name", ""}, {"members", new List<Dictionary<string, object>>()},
                {"pages", new List<Dictionary<string, object>>()}
            };
            while (!r.Eof) {
                int cid = r.ReadBer();
                if (cid == 0) break;
                int clen = r.ReadBer();
                var c = r.Slice(clen);
                switch (cid) {
                    case 0x01: tr["name"] = c.ReadString(clen); break;
                    case 0x02:
                        int mc = c.ReadBer();
                        var mems = new List<Dictionary<string, object>>();
                        for (int m = 0; m < mc; m++) {
                            int mid = c.ReadBer();
                            var mem = new Dictionary<string, object> { {"enemyId", 1}, {"x", 160}, {"y", 120}, {"invisible", false} };
                            while (!c.Eof) {
                                int mcid = c.ReadBer();
                                if (mcid == 0) break;
                                int mclen = c.ReadBer();
                                var mcR = c.Slice(mclen);
                                switch (mcid) {
                                    case 0x01: mem["enemyId"] = mcR.ReadBer(); break;
                                    case 0x02: mem["x"] = mcR.ReadBer(); break;
                                    case 0x03: mem["y"] = mcR.ReadBer(); break;
                                    case 0x04: mem["invisible"] = mcR.ReadBer() != 0; break;
                                }
                            }
                            mems.Add(mem);
                        }
                        tr["members"] = mems;
                        break;
                    case 0x0B:
                        int pc = c.ReadBer();
                        var pages = new List<Dictionary<string, object>>();
                        for (int p = 0; p < pc; p++) {
                            int pid = c.ReadBer();
                            var pg = new Dictionary<string, object> {
                                {"id", pid},
                                {"condition", new Dictionary<string, object> {
                                    {"flags", 0}, {"switchAId", 1}, {"switchBId", 1},
                                    {"variableId", 1}, {"variableValue", 0},
                                    {"turnA", 0}, {"turnB", 0},
                                    {"fatigueMin", 0}, {"fatigueMax", 100},
                                    {"enemyId", 0}, {"enemyHpMin", 0}, {"enemyHpMax", 100},
                                    {"actorId", 1}, {"actorHpMin", 0}, {"actorHpMax", 100}
                                }},
                                {"commands", new List<Dictionary<string, object>>()}
                            };
                            while (!c.Eof) {
                                int pcid = c.ReadBer();
                                if (pcid == 0) break;
                                int pclen = c.ReadBer();
                                var pcR = c.Slice(pclen);
                                if (pcid == 0x02) {
                                    var cond = (Dictionary<string, object>)pg["condition"];
                                    while (!pcR.Eof) {
                                        int ccid = pcR.ReadBer();
                                        if (ccid == 0) break;
                                        int cclen = pcR.ReadBer();
                                        var cc = pcR.Slice(cclen);
                                        switch (ccid) {
                                            case 0x01: cond["flags"] = cc.ReadBer(); break;
                                            case 0x02: cond["switchAId"] = cc.ReadBer(); break;
                                            case 0x03: cond["switchBId"] = cc.ReadBer(); break;
                                            case 0x04: cond["variableId"] = cc.ReadBer(); break;
                                            case 0x05: cond["variableValue"] = cc.ReadBer(); break;
                                            case 0x06: cond["turnA"] = cc.ReadBer(); break;
                                            case 0x07: cond["turnB"] = cc.ReadBer(); break;
                                            case 0x08: cond["fatigueMin"] = cc.ReadBer(); break;
                                            case 0x09: cond["fatigueMax"] = cc.ReadBer(); break;
                                            case 0x0A: cond["enemyId"] = cc.ReadBer(); break;
                                            case 0x0B: cond["enemyHpMin"] = cc.ReadBer(); break;
                                            case 0x0C: cond["enemyHpMax"] = cc.ReadBer(); break;
                                            case 0x0D: cond["actorId"] = cc.ReadBer(); break;
                                            case 0x0E: cond["actorHpMin"] = cc.ReadBer(); break;
                                            case 0x0F: cond["actorHpMax"] = cc.ReadBer(); break;
                                        }
                                    }
                                }
                                else if (pcid == 0x0C) pg["commands"] = ReadEventCommands(pcR);
                            }
                            pages.Add(pg);
                        }
                        tr["pages"] = pages;
                        break;
                }
            }
            list.Add(tr);
        }
        return list;
    }

    private static List<Dictionary<string, object>> ParseStates(LcfReader r) {
        int count = r.ReadBer();
        var list = new List<Dictionary<string, object>>(count);
        for (int i = 0; i < count; i++) {
            int id = r.ReadBer();
            var st = new Dictionary<string, object> {
                {"id", id}, {"name", ""}, {"persist", false}, {"color", 6}, {"priority", 50}, {"restriction", 0},
                {"holdTurn", 0}, {"autoReleaseProb", 0}, {"releaseByDamage", 0}
            };
            while (!r.Eof) {
                int cid = r.ReadBer();
                if (cid == 0) break;
                int clen = r.ReadBer();
                var c = r.Slice(clen);
                switch (cid) {
                    case 0x01: st["name"] = c.ReadString(clen); break;
                    case 0x02: st["persist"] = c.ReadBer() != 0; break;
                    case 0x03: st["color"] = c.ReadBer(); break;
                    case 0x04: st["priority"] = c.ReadBer(); break;
                    case 0x05: st["restriction"] = c.ReadBer(); break;
                    case 0x15: st["holdTurn"] = c.ReadBer(); break;
                    case 0x16: st["autoReleaseProb"] = c.ReadBer(); break;
                    case 0x17: st["releaseByDamage"] = c.ReadBer(); break;
                }
            }
            list.Add(st);
        }
        return list;
    }

    private static List<Dictionary<string, object>> ParseChipsets(LcfReader r) {
        int count = r.ReadBer();
        var list = new List<Dictionary<string, object>>(count);
        for (int i = 0; i < count; i++) {
            int id = r.ReadBer();
            var cs = new Dictionary<string, object> { {"id", id}, {"name", ""}, {"chipsetName", ""} };
            while (!r.Eof) {
                int cid = r.ReadBer();
                if (cid == 0) break;
                int clen = r.ReadBer();
                var c = r.Slice(clen);
                switch (cid) {
                    case 0x01: cs["name"] = c.ReadString(clen); break;
                    case 0x02: cs["chipsetName"] = c.ReadString(clen); break;
                    case 0x04:
                        var pl = new List<int>(clen);
                        for (int k = 0; k < clen; k++) pl.Add(c.ReadByte());
                        cs["passableLower"] = pl;
                        break;
                    case 0x05:
                        var pu = new List<int>(clen);
                        for (int k = 0; k < clen; k++) pu.Add(c.ReadByte());
                        cs["passableUpper"] = pu;
                        break;
                }
            }
            list.Add(cs);
        }
        return list;
    }

    private static Dictionary<string, string> ParseTerms(LcfReader r) {
        var terms = new Dictionary<string, string>();
        while (!r.Eof) {
            int cid = r.ReadBer();
            if (cid == 0) break;
            int clen = r.ReadBer();
            var c = r.Slice(clen);
            terms[cid.ToString()] = c.ReadString(clen);
        }
        return terms;
    }

    private static Dictionary<string, object> ParseSystem(LcfReader r) {
        var sys = new Dictionary<string, object>();
        while (!r.Eof) {
            int cid = r.ReadBer();
            if (cid == 0) break;
            int clen = r.ReadBer();
            var c = r.Slice(clen);
            switch (cid) {
                case 0x11: sys["titleName"] = c.ReadString(clen); break;
                case 0x12: sys["gameoverName"] = c.ReadString(clen); break;
                case 0x13: sys["systemName"] = c.ReadString(clen); break;
                case 0x16:
                    var party = new List<int>();
                    for (int i = 0; i + 1 < clen; i += 2) party.Add(c.ReadUInt16LE());
                    sys["party"] = party;
                    break;
                case 0x1F: sys["titleMusic"] = ReadAudio(c); break;
                case 0x20: sys["battleMusic"] = ReadAudio(c); break;
                case 0x21: sys["battleEndMusic"] = ReadAudio(c); break;
                case 0x22: sys["innMusic"] = ReadAudio(c); break;
                case 0x26: sys["gameoverMusic"] = ReadAudio(c); break;
                case 0x29: sys["cursorSe"] = ReadAudio(c); break;
                case 0x2A: sys["decisionSe"] = ReadAudio(c); break;
                case 0x2B: sys["cancelSe"] = ReadAudio(c); break;
                case 0x2C: sys["buzzerSe"] = ReadAudio(c); break;
            }
        }
        return sys;
    }

    private static Dictionary<string, string> ParseNamedList(LcfReader r) {
        int count = r.ReadBer();
        var dict = new Dictionary<string, string>(count);
        for (int i = 0; i < count; i++) {
            int id = r.ReadBer();
            string name = "";
            while (!r.Eof) {
                int cid = r.ReadBer();
                if (cid == 0) break;
                int clen = r.ReadBer();
                var c = r.Slice(clen);
                if (cid == 0x01) name = c.ReadString(clen);
            }
            if (!string.IsNullOrEmpty(name)) dict[id.ToString()] = name;
        }
        return dict;
    }

    private static List<Dictionary<string, object>> ParseCommonEvents(LcfReader r) {
        int count = r.ReadBer();
        var list = new List<Dictionary<string, object>>(count);
        for (int i = 0; i < count; i++) {
            int id = r.ReadBer();
            var ce = new Dictionary<string, object> {
                {"id", id}, {"name", ""}, {"trigger", 0}, {"switchFlag", false}, {"switchId", 1},
                {"commands", new List<Dictionary<string, object>>()}
            };
            while (!r.Eof) {
                int cid = r.ReadBer();
                if (cid == 0) break;
                int clen = r.ReadBer();
                var c = r.Slice(clen);
                switch (cid) {
                    case 0x01: ce["name"] = c.ReadString(clen); break;
                    case 0x0B: ce["trigger"] = c.ReadBer(); break;
                    case 0x0C: ce["switchFlag"] = c.ReadBer() != 0; break;
                    case 0x0D: ce["switchId"] = c.ReadBer(); break;
                    case 0x16: ce["commands"] = ReadEventCommands(c); break;
                }
            }
            list.Add(ce);
        }
        return list;
    }

    public static void DecodeXyzToPng(string xyzPath, string pngPath, bool transparentIndex0) {
        byte[] raw = File.ReadAllBytes(xyzPath);
        if (raw.Length < 10 || raw[0] != 'X' || raw[1] != 'Y' || raw[2] != 'Z' || raw[3] != '1') return;
        int w = raw[4] | (raw[5] << 8);
        int h = raw[6] | (raw[7] << 8);
        // Skip 2-byte zlib header (0x78 ...) for DeflateStream
        byte[] decompressed;
        using (var ms = new MemoryStream(raw, 10, raw.Length - 10))
        using (var ds = new DeflateStream(ms, CompressionMode.Decompress))
        using (var outMs = new MemoryStream()) {
            ds.CopyTo(outMs);
            decompressed = outMs.ToArray();
        }
        if (decompressed.Length < 768 + w * h) return;
        using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb)) {
            var rect = new Rectangle(0, 0, w, h);
            var bd = bmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            byte[] pixels = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++) {
                int idx = decompressed[768 + i];
                byte r = decompressed[idx * 3];
                byte g = decompressed[idx * 3 + 1];
                byte b = decompressed[idx * 3 + 2];
                byte a = (transparentIndex0 && idx == 0) ? (byte)0 : (byte)255;
                pixels[i * 4 + 0] = b;
                pixels[i * 4 + 1] = g;
                pixels[i * 4 + 2] = r;
                pixels[i * 4 + 3] = a;
            }
            Marshal.Copy(pixels, 0, bd.Scan0, pixels.Length);
            bmp.UnlockBits(bd);
            Directory.CreateDirectory(Path.GetDirectoryName(pngPath));
            bmp.Save(pngPath, ImageFormat.Png);
        }
    }

    public static void RunAll(string gameDir, string outDir) {
        var ser = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
        string dataDir = Path.Combine(outDir, "data");
        string mapsDir = Path.Combine(dataDir, "maps");
        Directory.CreateDirectory(mapsDir);

        Console.WriteLine("Parsing RPG_RT.lmt...");
        var lmt = ParseLmt(Path.Combine(gameDir, "RPG_RT.lmt"));
        File.WriteAllText(Path.Combine(dataDir, "maptree.json"), ser.Serialize(lmt), Encoding.UTF8);

        Console.WriteLine("Parsing RPG_RT.ldb...");
        var ldb = ParseLdb(Path.Combine(gameDir, "RPG_RT.ldb"));
        File.WriteAllText(Path.Combine(dataDir, "database.json"), ser.Serialize(ldb), Encoding.UTF8);

        var lmuFiles = Directory.GetFiles(gameDir, "Map*.lmu");
        Array.Sort(lmuFiles);
        Console.WriteLine("Parsing " + lmuFiles.Length + " maps...");
        foreach (var f in lmuFiles) {
            var m = ParseLmu(f);
            string baseName = Path.GetFileNameWithoutExtension(f);
            File.WriteAllText(Path.Combine(mapsDir, baseName + ".json"), ser.Serialize(m), Encoding.UTF8);
        }

        // Convert all .xyz to .png and copy .png into assets_original for reference & fallback
        string[] imgFolders = { "Title", "GameOver", "System", "FaceSet", "Picture", "Panorama", "Monster", "Backdrop", "CharSet", "ChipSet" };
        string origRoot = Path.Combine(outDir, "assets_original");
        int converted = 0, copied = 0;
        foreach (var folder in imgFolders) {
            string srcDir = Path.Combine(gameDir, folder);
            if (!Directory.Exists(srcDir)) continue;
            string dstDir = Path.Combine(origRoot, folder);
            Directory.CreateDirectory(dstDir);
            bool transp = (folder == "CharSet" || folder == "Monster" || folder == "ChipSet");
            foreach (var f in Directory.GetFiles(srcDir)) {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                string nameNoExt = Path.GetFileNameWithoutExtension(f);
                string dstPng = Path.Combine(dstDir, nameNoExt + ".png");
                if (ext == ".xyz") {
                    try { DecodeXyzToPng(f, dstPng, transp); converted++; }
                    catch (Exception ex) { Console.WriteLine("XYZ err " + f + ": " + ex.Message); }
                } else if (ext == ".png") {
                    File.Copy(f, dstPng, true);
                    copied++;
                }
            }
        }
        Console.WriteLine("Done! Converted XYZ: " + converted + ", Copied PNG: " + copied);

        // Copy Sound effects and Music files
        int soundCopied = 0, musicCopied = 0;
        string soundSrc = Path.Combine(gameDir, "Sound");
        if (Directory.Exists(soundSrc)) {
            string soundDst = Path.Combine(origRoot, "Sound");
            Directory.CreateDirectory(soundDst);
            foreach (var f in Directory.GetFiles(soundSrc)) {
                File.Copy(f, Path.Combine(soundDst, Path.GetFileName(f)), true);
                soundCopied++;
            }
        }
        string musicSrc = Path.Combine(gameDir, "Music");
        if (Directory.Exists(musicSrc)) {
            string musicDst = Path.Combine(origRoot, "Music_mid");
            Directory.CreateDirectory(musicDst);
            foreach (var f in Directory.GetFiles(musicSrc)) {
                File.Copy(f, Path.Combine(musicDst, Path.GetFileName(f)), true);
                musicCopied++;
            }
        }
        Console.WriteLine("Copied Sound: " + soundCopied + ", Copied Music: " + musicCopied);
    }
}
