-- Build 5875. Place after StudyManifest.lua in the isolated QA addon's TOC.
-- Only the visual command is used in the loop. Never cast the carrier IDs.
local ui = CreateFrame("Frame", "StudioStudy", UIParent)
ui:SetFrameStrata("DIALOG")
ui:SetWidth(510)
ui:SetHeight(49)
ui:SetPoint("TOP", UIParent, "TOP", 0, -4)
local label = ui:CreateFontString(nil, "OVERLAY", "GameFontNormal")
label:SetPoint("TOP",ui,"TOP",0,-1)
local function valid()
    return UnitName("player")=="Trst" and GetRealmName()=="Barrens Local"
end
local dots={}
for i=0,12 do
    local t=ui:CreateTexture(nil,"OVERLAY")
    t:SetPoint("TOPLEFT",UIParent,"TOPLEFT",i*10,-1)
    t:SetWidth(10)
    t:SetHeight(10)
    t:SetTexture(0,0,0)
    dots[i]=t
end
local function mark(num,phase)
    dots[0]:SetTexture(1,0,1)
    local code=num*8+mod(phase,8)
    for i=1,11 do
        if mod(code,2)==1 then dots[i]:SetTexture(0,1,1) else dots[i]:SetTexture(0,0,0) end
        code=math.floor(code/2)
    end
    if phase>=8 then dots[12]:SetTexture(1,1,0) else dots[12]:SetTexture(1,0,1) end
end
local idx,phase,at,waiting,delay,shot,auto,solo=1,0,nil,nil,0,nil,false,false
local nextShot,late,retake,turnUntil,variant=0,false,nil,nil,nil
local spaced=nil
local distance=11.6
local function status(text)
    label:SetText(idx.." / "..table.getn(StudioCases).."   "..(StudioCases[idx] and StudioCases[idx][1] or "").."    "..text)
end
local function stop(text)
    dots[0]:SetTexture(0,0,0)
    at=nil
    waiting=nil
    shot=nil
    auto=false
    status(text)
end
local function ready()
    return valid() and not UnitAffectingCombat("player") and UnitName("target")=="Deputy Willem"
        and not UnitIsPlayer("target") and not UnitIsDead("target")
end
local function send(id,num,when)
    if not ready() then stop("Select Deputy Willem") return end
    -- Filename resolution is one second. Space the actual captures,
    -- including transitions from long flights to instant casts.
    if GetTime()+when<nextShot then at=nextShot-when return end
    phase=num
    mark(idx,0)
    waiting=id
    at=GetTime()+4
    delay=when
    status("Sending "..id)
    SendChatMessage(".debug send visual "..id,"SAY")
end
local function advance()
    local c=StudioCases[idx]
    if not c then stop("Complete") return end
    local travel=0
    if c[5]>0 then travel=distance/c[5] end
    if spaced and phase==0 then
        send(c[3],8,math.max(.28,travel*.61))
    elseif spaced and phase==8 then
        send(c[3],9,travel+.76)
    elseif spaced then
        spaced=spaced+1
        if not StudySpaced[spaced] then stop("Complete") return end
        idx=StudySpaced[spaced]
        phase=0
        advance()
    elseif variant and phase==0 and StudyCharges and StudyCharges[idx] then
        send(StudyCharges[idx],1,.68)
    elseif variant and phase<7 then
        send(c[3],7,math.max(.22,travel*.61))
    elseif variant and StudyVariants[variant+1] then
        variant=variant+1
        idx=StudyVariants[variant]
        phase=0
        advance()
    elseif variant then
        stop("Complete")
    elseif late and phase==0 and c[6]==1 then
        send(c[3],6,travel*.61)
    elseif late and phase~=5 then
        send(c[3],5,travel+.59)
    elseif phase<1 and c[2]>0 then
        send(c[2],1,.68)
    elseif phase<2 then
        local early=.22
        if c[6]==1 then early=math.min(.70,travel*.46) end
        send(c[3],2,early)
    elseif phase<3 and c[7]==1 and travel>0 then
        -- A second GO gives a separate contact sample for short flights.
        send(c[3],3,travel+.17)
    elseif phase<4 and c[4]>0 then
        send(c[4],4,.48)
    elseif retake and StudyRetakes[retake+1] then
        retake=retake+1
        idx=StudyRetakes[retake]
        phase=0
        advance()
    elseif not retake and not solo and StudioCases[idx+1] then
        idx=idx+1
        phase=0
        advance()
    else
        stop("Complete")
    end
end
local function start(single,extra,retry,pair,space)
    if not valid() then return end
    if auto then stop("Stopped") return end
    if not ready() then TargetByName("Deputy Willem",true) end
    if not ready() then status("Select Deputy Willem") return end
    solo=single
    late=extra
    retake=nil
    variant=nil
    spaced=nil
    if space then
        spaced=1
        idx=StudySpaced[spaced]
    end
    if pair then
        idx=StudyVariants[1]
        variant=1
    end
    if retry and StudyRetakes and StudyRetakes[1] then
        idx=StudyRetakes[1]
        retake=1
    end
    phase=0
    auto=true
    at=GetTime()+(spaced and 6 or .6)
    status("Ready")
end
local function button(i,name,fn)
    local b=CreateFrame("Button","StudioStudyButton"..i,ui,"UIPanelButtonTemplate")
    if i==15 then b:SetPoint("TOPLEFT",ui,"TOPLEFT",0,-42)
    elseif i==14 then b:SetPoint("TOPLEFT",ui,"TOPLEFT",73,-42)
    elseif i<=7 then b:SetPoint("TOPLEFT",ui,"TOPLEFT",(i-1)*73,-18)
    else b:SetPoint("TOPLEFT",ui,"TOPLEFT",(i-6)*73,-42) end
    b:SetWidth(71)
    b:SetHeight(22)
    b:SetText(name)
    b:SetScript("OnClick",function() if valid() then fn() end end)
end
button(1,"Stage",function()
    if auto then return end
    SendChatMessage(".go xyzo -8938.07 -125.84 83.55 5.113 0","SAY")
end)
button(2,"Target",function() if not auto then TargetByName("Deputy Willem",true) end end)
button(3,"-1",function() if not auto then idx=math.max(1,idx-1) status("Ready") end end)
button(4,"+1",function() if not auto then idx=math.min(table.getn(StudioCases),idx+1) status("Ready") end end)
button(5,"+10",function() if not auto then idx=math.min(table.getn(StudioCases),idx+10) status("Ready") end end)
button(6,"One",function() start(true) end)
button(7,"Run/Stop",function() start(false) end)
button(8,"Later",function() if not auto then idx=1 start(false,true) end end)
button(9,"Retry",function() if not auto and StudyRetakes and StudyRetakes[1] then start(false,false,true) end end)
button(10,"Orbit",function()
    if auto or turnUntil then return end
    MoveViewLeftStart(.2)
    turnUntil=GetTime()+.62
end)
button(11,"Wide",function() if not auto then CameraZoomOut(12) end end)
button(12,"Close",function() if not auto then CameraZoomIn(8) end end)
button(13,"Field",function()
    if not auto and not UnitAffectingCombat("player") then
        SendChatMessage(".go xyzo -8950.46 -101 88.5 1.57 0","SAY")
    end
end)
if StudyVariants then
    button(14,"Pair",function() if not auto and StudyVariants[1] then start(false,false,false,true) end end)
end
if StudySpaced then
    button(15,"Spaced",function() if not auto and StudySpaced[1] then start(false,false,false,false,true) end end)
end
SLASH_STUDIOSTUDY1="/study"
SlashCmdList["STUDIOSTUDY"]=function(msg)
    if not valid() then return end
    stop("Stopped")
    local n=tonumber(msg)
    if n and StudioCases[n] then idx=n status("Ready") end
end
ui:RegisterEvent("PLAYER_ENTERING_WORLD")
ui:RegisterEvent("CHAT_MSG_SYSTEM")
ui:SetScript("OnEvent",function()
    if event=="PLAYER_ENTERING_WORLD" then
        if not valid() then ui:Hide() return end
        ui:Show()
        stop("Ready")
    elseif waiting and string.find(arg1,"Spell "..waiting.." visual on target 'Deputy Willem'",1,true) then
        mark(idx,phase)
        status("GO "..waiting.."  sample "..phase)
        waiting=nil
        shot=GetTime()+delay
        at=nil
    end
end)
ui:SetScript("OnUpdate",function()
    if turnUntil and GetTime()>=turnUntil then
        MoveViewLeftStop()
        turnUntil=nil
    end
    if not auto then return end
    local now=GetTime()
    if shot and now>=shot then
        shot=nil
        Screenshot()
        nextShot=now+1.12
        at=now+(spaced and 6 or .46)
    elseif at and now>=at then
        if waiting then stop("No ACK "..waiting) return end
        advance()
    end
end)
