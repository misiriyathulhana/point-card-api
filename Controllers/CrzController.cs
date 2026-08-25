using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data.SqlClient;
using System.Linq;
using System.Web.Http;
using ultrapos.Models;

namespace ultrapos.Controllers
{
    public class CrzController : ApiController
    {
        private string connString = ConfigurationManager.ConnectionStrings["MyConnection"].ConnectionString;
        [HttpPost]
        [Route("api/crzpoints/add")]
        public IHttpActionResult AddCrzAndPoints(CrzDataModel model)
        {
            using (SqlConnection con = new SqlConnection(connString))
            {
                con.Open();
                SqlTransaction trans = con.BeginTransaction();

                try
                {
                    string finalMemberID = model.MemberID;

                    // ⭐ 1️⃣ MemberID OR MobileNo required
                    if (string.IsNullOrWhiteSpace(model.MemberID) &&
                        string.IsNullOrWhiteSpace(model.MobileNo))
                    {
                        return Ok(new
                        {
                            Status = false,
                            Message = "Either MemberID or MobileNo must be provided"
                        });
                    }

                    string cleanMobile = null;
                    string last9 = null;

                    // ⭐ 2️⃣ Clean MobileNo (digits only)
                    if (!string.IsNullOrWhiteSpace(model.MobileNo))
                    {
                        cleanMobile = new string(model.MobileNo.Where(char.IsDigit).ToArray());

                        // ✅ UAE mobile → 9 digits minimum
                        if (cleanMobile.Length < 9)
                        {
                            trans.Rollback();
                            return Ok(new
                            {
                                Status = false,
                                Message = "Invalid UAE Mobile Number"
                            });
                        }

                        // ✅ Use LAST 9 digits
                        last9 = cleanMobile.Substring(cleanMobile.Length - 9);
                    }

                    // ⭐ 3️⃣ Find Member using MobileNo (FIXED)
                    if (string.IsNullOrEmpty(finalMemberID) && last9 != null)
                    {
                        SqlCommand mobCmd = new SqlCommand(@"
                    SELECT regNo 
                    FROM points_registration
                    WHERE RIGHT(
                            REPLACE(REPLACE(REPLACE(mobileNo1,'-',''),' ',''),'+',''), 9
                          ) = @mob
                       OR RIGHT(
                            REPLACE(REPLACE(REPLACE(mobileNo2,'-',''),' ',''),'+',''), 9
                          ) = @mob",
                            con, trans);

                        mobCmd.Parameters.AddWithValue("@mob", last9);

                        object regObj = mobCmd.ExecuteScalar();
                        if (regObj != null)
                            finalMemberID = regObj.ToString();
                    }

                    // ⭐ 4️⃣ If Member not found → Save CRZ only
                    if (string.IsNullOrEmpty(finalMemberID))
                    {
                        SqlCommand crzOnlyCmd = new SqlCommand(@"
                    INSERT INTO crz_data
                    (invoiceID, invoiceAmount, discountAmt, discBarcode, updateDateTime)
                    VALUES
                    (@invoiceID, @invoiceAmount, @discountAmt, @discBarcode, @updateDateTime)",
                            con, trans);

                        crzOnlyCmd.Parameters.AddWithValue("@invoiceID", model.InvoiceID);
                        crzOnlyCmd.Parameters.AddWithValue("@invoiceAmount", model.InvoiceAmount);
                        crzOnlyCmd.Parameters.AddWithValue("@discountAmt", model.DiscountAmt);
                        crzOnlyCmd.Parameters.AddWithValue("@discBarcode",
                            (object)model.DiscBarcode ?? DBNull.Value);
                        crzOnlyCmd.Parameters.AddWithValue("@updateDateTime", model.CrzDateTime);

                        crzOnlyCmd.ExecuteNonQuery();
                        trans.Commit();

                        return Ok(new
                        {
                            Status = false,
                            Message = "CRZ saved — Points not added (Member not found)"
                        });
                    }

                    // ⭐ 5️⃣ Get Card ID
                    SqlCommand memCmd = new SqlCommand(
                        "SELECT cardID FROM points_registration WHERE regNo=@regNo",
                        con, trans);

                    memCmd.Parameters.AddWithValue("@regNo", finalMemberID);
                    object cardIdObj = memCmd.ExecuteScalar();

                    if (cardIdObj == null)
                    {
                        trans.Rollback();
                        return Ok(new
                        {
                            Status = false,
                            Message = "Member has no loyalty card assigned"
                        });
                    }

                    string cardId = cardIdObj.ToString();

                    // ⭐ 6️⃣ Insert CRZ
                    SqlCommand crzInsert = new SqlCommand(@"
                INSERT INTO crz_data
                (invoiceID, invoiceAmount, discountAmt, discBarcode, updateDateTime)
                VALUES
                (@invoiceID, @invoiceAmount, @discountAmt, @discBarcode, @updateDateTime)",
                        con, trans);

                    crzInsert.Parameters.AddWithValue("@invoiceID", model.InvoiceID);
                    crzInsert.Parameters.AddWithValue("@invoiceAmount", model.InvoiceAmount);
                    crzInsert.Parameters.AddWithValue("@discountAmt", model.DiscountAmt);
                    crzInsert.Parameters.AddWithValue("@discBarcode",
                        (object)model.DiscBarcode ?? DBNull.Value);
                    crzInsert.Parameters.AddWithValue("@updateDateTime", model.CrzDateTime);
                    crzInsert.ExecuteNonQuery();

                    // ⭐ 7️⃣ Fetch Card Rules
                    SqlCommand cardCmd = new SqlCommand(
                        "SELECT PCAmount, PCPoints FROM loyalty_card_master WHERE cardID=@cardID",
                        con, trans);

                    cardCmd.Parameters.AddWithValue("@cardID", cardId);
                    SqlDataReader dr = cardCmd.ExecuteReader();

                    if (!dr.Read())
                    {
                        dr.Close();
                        trans.Rollback();
                        return Ok(new { Status = false, Message = "Loyalty card settings missing" });
                    }

                    decimal pcAmount = Convert.ToDecimal(dr["PCAmount"]);
                    decimal pcPoints = Convert.ToDecimal(dr["PCPoints"]);
                    dr.Close();

                    // ⭐ 8️⃣ Calculate Points
                    decimal totalAmount = model.InvoiceAmount - model.DiscountAmt;
                    if (totalAmount < 0) totalAmount = 0;

                    decimal earnedPoints = 0;
                    if (pcAmount > 0)
                        earnedPoints = (totalAmount / pcAmount) * pcPoints;

                    // ⭐ 9️⃣ Insert Points
                    SqlCommand tpCmd = new SqlCommand(@"
                INSERT INTO trans_points
                (invoiceNo, memberID, cardAmount, cardPoints, updateDateTime)
                VALUES
                (@invoiceNo, @memberID, @cardAmount, @cardPoints, @updateDateTime)",
                        con, trans);

                    tpCmd.Parameters.AddWithValue("@invoiceNo", model.InvoiceID);
                    tpCmd.Parameters.AddWithValue("@memberID", finalMemberID);
                    tpCmd.Parameters.AddWithValue("@cardAmount", totalAmount);
                    tpCmd.Parameters.AddWithValue("@cardPoints", earnedPoints);
                    tpCmd.Parameters.AddWithValue("@updateDateTime", model.CrzDateTime);
                    tpCmd.ExecuteNonQuery();

                    trans.Commit();

                    return Ok(new
                    {
                        Status = true,
                        Message = "Successful",
                        EarnedPoints = earnedPoints,
                        MemberID = finalMemberID
                    });
                }
                catch (Exception ex)
                {
                    trans.Rollback();
                    return Ok(new
                    {
                        Status = false,
                        Message = "Error: " + ex.Message
                    });
                }
            }
        }


        // 2️⃣ List all CRZ data
        [HttpGet]
        [Route("api/crz/list")]
        public IHttpActionResult GetAllCrz()
        {
            List<object> crzList = new List<object>();
            using (SqlConnection con = new SqlConnection(connString))
            {
                SqlCommand cmd = new SqlCommand("SELECT * FROM crz_data ORDER BY invoiceID", con);
                con.Open();
                SqlDataReader dr = cmd.ExecuteReader();
                while (dr.Read())
                {
                    crzList.Add(new
                    {
                       // CrzID = dr["crzID"],  // ✅ Real CRZ ID from DB
                        InvoiceID = dr["invoiceID"].ToString(),
                        InvoiceAmount = dr["invoiceAmount"],
                        DiscountAmt = dr["discountAmt"],
                        DiscBarcode = dr["discBarcode"].ToString(),
                        UpdateDateTime = dr["updateDateTime"],
                        CrzMessage = dr["crzMessage"].ToString(),
                        CrzResponse = dr["crzResponse"].ToString()
                    });
                }
            }
            return Ok(crzList);
        }
    }
}
