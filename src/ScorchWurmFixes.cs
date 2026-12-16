using System;
using BepInEx;
using EntityStates.Scorchling;
using Logger;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using R2API.Utils;
using RoR2;
using RoR2.CharacterAI;
using RoR2.ContentManagement;
using RoR2BepInExPack.GameAssetPathsBetter;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace ScorchWurmFixes;

[BepInPlugin(PluginGUID, PluginName, PluginVersion)]

public class ScorchWurmFixes : BaseUnityPlugin
{
    public const string PluginGUID = PluginAuthor + "." + PluginName;
    public const string PluginAuthor = "Onyx";
    public const string PluginName = "ScorchWurmFixes";
    public const string PluginVersion = "1.0.2";

	static Vector3 detectionBounds = new(0.3f, 2.5f, 0.3f);
	static Vector3 yOffset = Vector3.up * (detectionBounds.y + 0.5f);

	public void Awake()
    {
		Log.Init(Logger);

		AssetReferenceT<GameObject> moonMatRef = new(RoR2_DLC2_Scorchling.ScorchlingMaster_prefab);
		AssetAsyncReferenceManager<GameObject>.LoadAsset(moonMatRef).Completed += (x) =>
		{
			foreach (AISkillDriver component in x.Result.GetComponents<AISkillDriver>())
			{
				if (component.customName == "Breach")
				{
					component.enabled = false;
				}
				if (component.customName == "ChaseOffNodegraph")
				{
					component.enabled = false;
				}
				if (component.customName == "ChaseOffNodegraphClose")
				{
					component.maxDistance = 70f;
				}
				if (component.customName == "FollowNodeGraphToTarget")
				{
					component.minDistance = 0;
					component.driverUpdateTimerOverride = 1f;
				}
			}
		};

		AssetAsyncReferenceManager<GameObject>.LoadAsset(new(RoR2_DLC2_Scorchling.ScorchlingBody_prefab)).Completed += (x) =>
		{
			Transform detectionObj = x.Result.transform.Find("BurrowedEnemyDetection");
			if (detectionObj)
			{
				detectionObj.transform.localScale = new Vector3(4, 20, 4);
				detectionObj.transform.position = new Vector3(0, 10, 0);
			}
		};

		On.EntityStates.Scorchling.ScorchlingBreach.OnEnter += ScorchlingBreach_OnEnter;
		IL.EntityStates.Scorchling.ScorchlingBreach.OnEnter += IL_ScorchlingBreach_OnEnter;
		On.EnemyDetection.OnTriggerEnter += EnemyDetection_OnTriggerEnter;
	}

    private void EnemyDetection_OnTriggerEnter(On.EnemyDetection.orig_OnTriggerEnter orig, EnemyDetection self, Collider other)
    {
        orig(self, other);
		if (self.stateMachine.TryGetComponent(out BaseAI baseAI))
		{
			baseAI.SetCustomTargetGameObject(other.gameObject);
		}
    }

    private void IL_ScorchlingBreach_OnEnter(ILContext il)
    {
        ILCursor c = new(il);

		// Any ScorchlingBreach field: the target body field was renamed (enemyCBody -> targetBody) in 1.5.x.
		// The other breachPosition store reads characterBody, a property, so it can't match here.
		if (c.TryGotoNext(MoveType.After,
			x => x.MatchLdfld(out FieldReference field) && field.DeclaringType.Name == nameof(ScorchlingBreach),
			x => x.MatchCallOrCallvirt(typeof(CharacterBody).GetPropertyGetter(nameof(CharacterBody.footPosition))),
			x => x.MatchStfld(typeof(ScorchlingBreach), nameof(ScorchlingBreach.breachPosition))
		))
		{
			c.Emit(OpCodes.Ldarg_0);
			c.EmitDelegate<Action<ScorchlingBreach>>(disableTeleport);
		} else
		{
			Log.Error(il.Method.Name + "Failed to find patch location");
		}

		static void disableTeleport(ScorchlingBreach self)
		{
			self.breachPosition = self.characterBody.footPosition;
		}
    }

    private void ScorchlingBreach_OnEnter(On.EntityStates.Scorchling.ScorchlingBreach.orig_OnEnter orig, EntityStates.Scorchling.ScorchlingBreach self)
    {
        if (Physics.CheckBox(self.characterBody.footPosition + yOffset, detectionBounds, Quaternion.identity, LayerIndex.world.mask) &&
		self.characterBody && self.characterBody.master && self.characterBody.master.TryGetComponent(out BaseAI baseAI) &&
		self.characterBody.TryGetComponent(out ScorchlingController scorchlingController))
		{
			self.outer.SetNextStateToMain();
			AISkillDriver followNodes = null;
			foreach (AISkillDriver component in self.characterBody.master.GetComponents<AISkillDriver>())
			{
				if (component.customName == "FollowNodeGraphToTarget")
				{
					followNodes = component;
				}
			}
			if (followNodes)
			{
				BaseAI.SkillDriverEvaluation? driverEvaluation = baseAI.EvaluateSingleSkillDriver(in baseAI.skillDriverEvaluation, followNodes, 1);
				if (driverEvaluation.HasValue)
				{
					Log.Info("yay");
					baseAI.BeginSkillDriver(driverEvaluation.Value);
					scorchlingController.enemyDetection.Enable();
					return;
				}
			}
		} else
		{
			orig(self);
		}
    }
}
