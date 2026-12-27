namespace ProteoFM.Modules.WorkOrders;

/// <summary>What decides who may do a piece of work. Maintenance that has no work order yet answers the same questions.</summary>
internal interface IAssignableWork
{
    Guid FacilityId { get; }

    /// <summary>Null means directly in the site.</summary>
    Guid? LocationId { get; }

    Guid? CategoryId { get; }

    Guid WorkTypeId { get; }

    Guid? TeamId { get; }

    Guid? DepartmentId { get; }
}
