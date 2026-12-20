-- Teste de ordem dos mods do SBModKit. Gerado por "sbmod lab ordem"; é só para o teste, e pode ser apagado depois.
-- Carrega um arquivo por caso, vê de qual pak ele veio e anota em resultado.txt, na pasta deste script. Não muda nada no
-- jogo: os arquivos são novos, e nada mais os usa.

local UEHelpers = require("UEHelpers")

local Tag = "[SBModKitOrdem] "

local Cases = {
    --[[CASOS]]
}

-- A pasta do mod, a partir do caminho deste arquivo: .../SBModKitOrdem/Scripts/main.lua
local function ResultPath()
    local source = debug.getinfo(1, "S").source:gsub("^@", "")
    local folder = source:match("^(.*)[/\\][^/\\]+[/\\][^/\\]+$")
    return (folder or "Mods/SBModKitOrdem") .. "/resultado.txt"
end

-- O número gravado no arquivo que o jogo leu, ou nil e o motivo.
local function ReadMark(path)
    local helpers = StaticFindObject("/Script/AssetRegistry.Default__AssetRegistryHelpers")
    if not helpers or not helpers:IsValid() then return nil, "o jogo ainda não deixa carregar arquivos" end
    local asset = helpers:GetAsset({ ["ObjectPath"] = UEHelpers.FindOrAddFName(path) })
    if not asset or not asset:IsValid() then return nil, "o jogo não carregou o arquivo" end
    return math.floor(asset.Density + 0.5)
end

local Done = false

local function Run()
    if Done then return end
    local lines, loaded = {}, 0
    for _, case in ipairs(Cases) do
        local ok, mark, problem = pcall(ReadMark, case.asset)
        if not ok then mark, problem = nil, "erro: " .. tostring(mark) end
        local winner = mark and case.candidates[mark]
        if mark then loaded = loaded + 1 end
        table.insert(lines, case.id .. ". " .. case.question)
        if winner then
            table.insert(lines, "    venceu " .. winner.file)
            table.insert(lines, "    " .. winner.meaning)
        else
            table.insert(lines, "    sem resposta: " .. (problem or ("número inesperado, " .. tostring(mark))))
        end
        table.insert(lines, "")
        print(Tag .. case.id .. "=" .. tostring(mark or "nada") .. "\n")
    end
    -- Cedo demais, nada carrega; fica para a próxima vez em que o jogo abrir um mapa.
    Done = loaded > 0
    local summary = string.format("%d de %d casos com resposta, em %s", loaded, #Cases, os.date("%Y-%m-%d %H:%M:%S"))
    print(Tag .. summary .. "\n")
    local file, reason = io.open(ResultPath(), "w")
    if not file then
        print(Tag .. "nao consegui gravar o resultado: " .. tostring(reason) .. "\n")
        return
    end
    file:write("Ordem dos mods: ", summary, "\n\n", table.concat(lines, "\n"), "\n")
    file:close()
end

RegisterLoadMapPostHook(function()
    Run()
end)

-- Se o menu já estava aberto quando o script começou, nenhum mapa vai abrir sozinho.
ExecuteWithDelay(20000, function()
    ExecuteInGameThread(Run)
end)
