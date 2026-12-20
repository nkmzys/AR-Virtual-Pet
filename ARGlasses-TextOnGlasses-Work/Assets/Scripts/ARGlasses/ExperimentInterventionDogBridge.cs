using System;
using Experiment1;
using UnityEngine;

// Condition-specific adapter: shared intervention scripts remain independent of dogs/AR.
public sealed class ExperimentInterventionDogBridge : MonoBehaviour
{
    [SerializeField] private InterventionController controller;
    [SerializeField] private HealthBehaviorAnimationController dog;

    private bool accepted;
    private bool hasFinishedIntervention;

    public void ResetForExperiment()
    {
        accepted = false;
        hasFinishedIntervention = false;
        if (dog != null) dog.SetInterventionBehavior(InterventionDogBehavior.Idle);
    }

    private void OnEnable()
    {
        if (controller == null || dog == null)
        {
            Debug.LogError("Mobile intervention controller/dog reference is missing.", this);
            return;
        }
        controller.StateChanged += ApplyState;
        controller.ExperimentEvent += TrackChoice;
        ApplyState(controller.State);
    }

    private void OnDisable()
    {
        if (controller != null)
        {
            controller.StateChanged -= ApplyState;
            controller.ExperimentEvent -= TrackChoice;
        }
    }

    private void TrackChoice(string eventName, DateTimeOffset timestamp)
    {
        if (eventName == "accepted") accepted = true;
        else if (eventName == "declined") accepted = false;
    }

    private void ApplyState(InterventionState state)
    {
        switch (state)
        {
            case InterventionState.Prompt:
                dog.SetInterventionBehavior(InterventionDogBehavior.WalkRequest); break;
            case InterventionState.Exercise:
                dog.SetInterventionBehavior(InterventionDogBehavior.Happy); break;
            case InterventionState.Finish:
                hasFinishedIntervention = true;
                dog.SetInterventionBehavior(accepted ? InterventionDogBehavior.VeryHappy : InterventionDogBehavior.Sleepy); break;
            default:
                accepted = false;
                dog.SetInterventionBehavior(hasFinishedIntervention ? InterventionDogBehavior.Resting : InterventionDogBehavior.Idle); break;
        }
    }
}
