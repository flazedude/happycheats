local p = dofile("modules/railgrade/Scripts/protocol.lua")
local function parse(body)
    return p.parse("schema_version=1\nsession_id=session_A\nrequest_id=" .. ("a"):rep(32)
        .. "\nclient=" .. ("0"):rep(32) .. "\ncreated_utc=200\naction=" .. body .. "\n", "session_A", 202)
end
assert(parse("rg_money\nvalue=0").value == 0)
assert(parse("rg_money\nvalue=100000000").value == 100000000)
assert(parse("rg_speed\nenabled=0").enabled == false)
assert(parse("rg_freeze\nenabled=1").enabled)
assert(parse("rg_multiplier\nvalue=5").value == 5)
assert(parse("rg_reset") and parse("disable_all") and parse("rg_research"))
assert(parse("rg_pause\nenabled=1").enabled)
for _, invalid in ipairs({"rg_money","rg_money\nvalue=100000001","rg_money\nvalue=5e3","rg_money\nvalue=-1",
    "rg_money\nvalue=1.5","rg_money\nvalue=1\nvalue=2","rg_rich\nenabled=2","rg_speed\nvalue=2",
    "rg_multiplier\nvalue=4","rg_speed","rg_freeze\nenabled=1\nvalue=3","rg_reset\nenabled=0",
    "disable_all\nextra=1","rg_reset\nrequest_id=1","unknown","../file"}) do assert(not parse(invalid), invalid) end
assert(p.json({message='a"b',flag=false}) == '{"flag":false,"message":"a\\"b"}')
