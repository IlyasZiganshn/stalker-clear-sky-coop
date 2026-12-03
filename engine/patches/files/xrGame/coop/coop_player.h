#pragma once

struct lua_State;
class CActor;
class IGameObject;

// Game-side glue for coopnet: publishes the local actor transform and its
// spawn blob, and spawns/removes remote player dolls. Everything about
// encoding, rate limiting and transport lives in the bridge.
namespace coop
{
void PublishLocalPlayer(CActor* actor);
void OnLevelStop();
void OnRender();
bool IsRemoteDollId(u16 gameId);
bool IsRemoteDollDowned(u16 gameId);
u32 FindRemoteNetId(u16 gameId);
bool GetRemotePeerName(u16 gameId, char* out, u32 capacity);
bool IsPlayerOrDoll(IGameObject* obj);

// Skin, status, downed protection and script-level coop module exports
void RegisterScriptBindings(lua_State* luaState);
void SetLocalSkinVisual(pcstr visualPath);
pcstr GetLocalSkinVisual();
void SetLocalDowned(bool downed);
bool GetLocalDowned();
bool AdjustIncomingHit(CActor* actor, float& power);
bool ShouldPreventDeath(CActor* actor, IGameObject* who);

// Task, infoportion and cutscene synchronization
void OnReceiveInfo(pcstr infoId);
void OnDisableInfo(pcstr infoId);
void OnTaskGiven(pcstr taskId);
void OnTaskState(pcstr taskId, u32 state, u32 objectiveId);
void PollCoopRpc();
bool IsLocalInCutscene();
bool ShouldHideRemoteDolls();
bool IsInCutscene();
} // namespace coop