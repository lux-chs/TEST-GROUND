using UnityEngine;

public class ResetBoolOnEnter : StateMachineBehaviour
{
    public string targetBool = "Jump";
    public bool status = false;

    override public void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        animator.SetBool(targetBool, status);
    }
}
