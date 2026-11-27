namespace Vibrissa.Parsing.AST;

public abstract class AssignmentStatement : Statement
{
    protected AssignmentStatement(Uri file) : base(file)
    {

    }

    public abstract SimpleAssignmentStatement ToAssignment();
}
