using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data.SqlClient;
using System.IO;
using System.Web;
using System.Web.Http;
using ultrapos.Models;

namespace ultrapos.Controllers
{
    [RoutePrefix("api/offers")]
    public class OffersController : ApiController
    {
        private readonly string connString =
            ConfigurationManager.ConnectionStrings["MyConnection"].ConnectionString;

        // ============================
        // POST : api/offers/create
        // ============================
        [HttpPost]
        [Route("create")]
        public IHttpActionResult CreateOffer()
        {
            try
            {
                var httpRequest = HttpContext.Current.Request;

                // Validation
                if (string.IsNullOrEmpty(httpRequest.Form["offerName"]))
                    return Ok(new { Status = false, Message = "Offer name required" });

                if (httpRequest.Files.Count == 0)
                    return Ok(new { Status = false, Message = "Offer image required" });

                // Server Current DateTime
                DateTime currentDateTime = DateTime.UtcNow;

                string offerID = Guid.NewGuid().ToString();
                string offerName = httpRequest.Form["offerName"];
                string offerDesc = httpRequest.Form["offerDesc"] ?? "";

                // NEW Shopify URL
                string offerLink = httpRequest.Form["offerLink"] ?? "";

                DateTime startDate = DateTime.Parse(httpRequest.Form["StartDate"]);
                DateTime endDate = DateTime.Parse(httpRequest.Form["endDate"]);

                // Auto Offer Status
                string offerStatus;
                if (currentDateTime.Date >= startDate.Date &&
                    currentDateTime.Date <= endDate.Date)
                    offerStatus = "Active";
                else
                    offerStatus = "Expired";

                // Save Image
                HttpPostedFile postedFile = httpRequest.Files[0];
                string fileName = offerID + "_" + Path.GetFileName(postedFile.FileName);
                string folderPath = HttpContext.Current.Server.MapPath("~/Uploads/Offers/");

                if (!Directory.Exists(folderPath))
                    Directory.CreateDirectory(folderPath);

                postedFile.SaveAs(Path.Combine(folderPath, fileName));

                // Insert into Database
                using (SqlConnection con = new SqlConnection(connString))
                {
                    con.Open();

                    string query = @"
            INSERT INTO offer_master
            (offerID, offerName, offerDesc, StartDate, endDate, createDate, offerStatus, offerLink)
            VALUES
            (@offerID, @offerName, @offerDesc, @StartDate, @endDate, @createDate, @offerStatus, @offerLink)";

                    SqlCommand cmd = new SqlCommand(query, con);
                    cmd.Parameters.AddWithValue("@offerID", offerID);
                    cmd.Parameters.AddWithValue("@offerName", offerName);
                    cmd.Parameters.AddWithValue("@offerDesc", offerDesc);
                    cmd.Parameters.AddWithValue("@StartDate", startDate);
                    cmd.Parameters.AddWithValue("@endDate", endDate);
                    cmd.Parameters.AddWithValue("@createDate", currentDateTime);
                    cmd.Parameters.AddWithValue("@offerStatus", offerStatus);
                    cmd.Parameters.AddWithValue("@offerLink", offerLink);

                    cmd.ExecuteNonQuery();
                }

                return Ok(new
                {
                    Status = true,
                    Message = "Offer created successfully",
                    OfferID = offerID,
                    OfferStatus = offerStatus,
                    OfferLink = offerLink
                });
            }
            catch (Exception ex)
            {
                return Ok(new { Status = false, Message = ex.Message });
            }
        }
        // ============================
        // GET : api/offers/list
        // ============================
        [HttpGet]
        [Route("list")]
        public IHttpActionResult ListOffers()
        {
            try
            {
                DateTime today = DateTime.UtcNow.Date;

                List<OfferModel> offers = new List<OfferModel>();
                string folderUrl = "/Uploads/Offers/";
                string folderPath = HttpContext.Current.Server.MapPath("~/Uploads/Offers/");

                using (SqlConnection con = new SqlConnection(connString))
                {
                    con.Open();

                    string query = @"
            SELECT * FROM offer_master
            WHERE @today BETWEEN
                  CAST(StartDate AS DATE)
                  AND CAST(endDate AS DATE)
            ORDER BY StartDate DESC";

                    SqlCommand cmd = new SqlCommand(query, con);
                    cmd.Parameters.AddWithValue("@today", today);

                    SqlDataReader dr = cmd.ExecuteReader();
                    while (dr.Read())
                    {
                        string offerID = dr["offerID"].ToString();
                        string imageUrl = null;

                        if (Directory.Exists(folderPath))
                        {
                            var files = Directory.GetFiles(folderPath, offerID + "_*.*");
                            if (files.Length > 0)
                            {
                                imageUrl =
                                    HttpContext.Current.Request.Url.GetLeftPart(UriPartial.Authority)
                                    + folderUrl + Path.GetFileName(files[0]);
                            }
                        }

                        offers.Add(new OfferModel
                        {
                            offerID = offerID,
                            offerName = dr["offerName"].ToString(),
                            offerDesc = dr["offerDesc"].ToString(),
                            StartDate = Convert.ToDateTime(dr["StartDate"]),
                            endDate = Convert.ToDateTime(dr["endDate"]),
                            createDate = Convert.ToDateTime(dr["createDate"]),
                            offerStatus = dr["offerStatus"].ToString(),
                            offerImage = imageUrl,

                            // NEW FIELD
                            offerLink = dr["offerLink"] == DBNull.Value
                                        ? ""
                                        : dr["offerLink"].ToString()
                        });
                    }
                }

                return Ok(new
                {
                    Status = true,
                    Count = offers.Count,
                    Offers = offers
                });
            }
            catch (Exception ex)
            {
                return Ok(new { Status = false, Message = ex.Message });
            }
        }

        // ============================
        // PUT : api/offers/edit/{id}
        // ============================
        [HttpPut]
        [Route("edit/{id}")]
        public IHttpActionResult EditOffer(string id)
        {
            try
            {
                var httpRequest = HttpContext.Current.Request;

                if (string.IsNullOrEmpty(httpRequest.Form["offerName"]))
                    return Ok(new { Status = false, Message = "Offer name required" });

                DateTime currentDateTime = DateTime.UtcNow;

                string offerName = httpRequest.Form["offerName"];
                string offerDesc = httpRequest.Form["offerDesc"] ?? "";

                // NEW Shopify URL
                string offerLink = httpRequest.Form["offerLink"] ?? "";

                DateTime startDate = DateTime.Parse(httpRequest.Form["StartDate"]);
                DateTime endDate = DateTime.Parse(httpRequest.Form["endDate"]);

                // Auto Offer Status
                string offerStatus;
                if (currentDateTime.Date >= startDate.Date &&
                    currentDateTime.Date <= endDate.Date)
                    offerStatus = "Active";
                else
                    offerStatus = "Expired";

                // Image Handling
                string folderPath = HttpContext.Current.Server.MapPath("~/Uploads/Offers/");

                if (httpRequest.Files.Count > 0)
                {
                    HttpPostedFile postedFile = httpRequest.Files[0];
                    string newFileName = id + "_" + Path.GetFileName(postedFile.FileName);

                    if (!Directory.Exists(folderPath))
                        Directory.CreateDirectory(folderPath);

                    // Delete old image
                    string[] oldFiles = Directory.GetFiles(folderPath, id + "_*.*");
                    foreach (var file in oldFiles)
                        System.IO.File.Delete(file);

                    postedFile.SaveAs(Path.Combine(folderPath, newFileName));
                }

                // Update DB
                using (SqlConnection con = new SqlConnection(connString))
                {
                    con.Open();

                    string query = @"
            UPDATE offer_master 
            SET offerName=@offerName,
                offerDesc=@offerDesc,
                StartDate=@StartDate,
                endDate=@endDate,
                offerStatus=@offerStatus,
                offerLink=@offerLink
            WHERE offerID=@offerID";

                    SqlCommand cmd = new SqlCommand(query, con);
                    cmd.Parameters.AddWithValue("@offerID", id);
                    cmd.Parameters.AddWithValue("@offerName", offerName);
                    cmd.Parameters.AddWithValue("@offerDesc", offerDesc);
                    cmd.Parameters.AddWithValue("@StartDate", startDate);
                    cmd.Parameters.AddWithValue("@endDate", endDate);
                    cmd.Parameters.AddWithValue("@offerStatus", offerStatus);
                    cmd.Parameters.AddWithValue("@offerLink", offerLink);

                    int rows = cmd.ExecuteNonQuery();
                    if (rows == 0)
                        return Ok(new { Status = false, Message = "Offer not found" });
                }

                return Ok(new
                {
                    Status = true,
                    Message = "Offer updated successfully",
                    OfferID = id,
                    OfferStatus = offerStatus,
                    OfferLink = offerLink
                });
            }
            catch (Exception ex)
            {
                return Ok(new { Status = false, Message = ex.Message });
            }
        }

        // ============================
        // DELETE : api/offers/delete/{id}
        // ============================
        [HttpDelete]
        [Route("delete/{id}")]
        public IHttpActionResult DeleteOffer(string id)
        {
            try
            {
                int rows = 0;

                using (SqlConnection con = new SqlConnection(connString))
                {
                    con.Open();

                    string query = "DELETE FROM offer_master WHERE offerID=@offerID";

                    SqlCommand cmd = new SqlCommand(query, con);
                    cmd.Parameters.AddWithValue("@offerID", id);

                    rows = cmd.ExecuteNonQuery();
                }

                if (rows == 0)
                {
                    return Ok(new
                    {
                        Status = false,
                        Message = "Offer not found"
                    });
                }

                // Delete Image from Folder
                string folderPath = HttpContext.Current.Server.MapPath("~/Uploads/Offers/");

                if (Directory.Exists(folderPath))
                {
                    string[] files = Directory.GetFiles(folderPath, id + "_*.*");

                    foreach (var file in files)
                    {
                        System.IO.File.Delete(file);
                    }
                }

                return Ok(new
                {
                    Status = true,
                    Message = "Offer deleted successfully"
                });
            }
            catch (Exception ex)
            {
                return Ok(new
                {
                    Status = false,
                    Message = ex.Message
                });
            }
        }
    }
}
